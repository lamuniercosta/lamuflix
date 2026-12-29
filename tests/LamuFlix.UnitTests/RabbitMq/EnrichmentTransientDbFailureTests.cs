using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace LamuFlix.UnitTests.RabbitMq;

public sealed class EnrichmentTransientDbFailureTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task HandleAsync_TransientDbException_PublishesRetryWithSameAttemptAndAcknowledgesOnce()
    {
        // arrange
        var request = new EnrichmentRequested(new MovieId(42), Attempt: 2);
        var publishChannel = NewOpenPublishChannel();
        var dbException = new FakeDbException(isTransient: true);
        var logger = new RecordingLogger<EnrichmentConsumer>();
        var consumer = NewConsumer(dbException, publishChannel, logger);
        var consumerChannel = Substitute.For<IChannel>();
        var delivery = NewDelivery(request);

        // act
        await InvokeHandleAsync(consumer, consumerChannel, delivery);

        // assert
        await publishChannel.Received(1).BasicPublishAsync(
            RabbitMqTopology.ExchangeName,
            RabbitMqTopology.RetryRoutingKey,
            mandatory: true,
            Arg.Any<BasicProperties>(),
            Arg.Is<ReadOnlyMemory<byte>>(body => DeserializeRequest(body) == request),
            Arg.Any<CancellationToken>());
        await consumerChannel.Received(1).BasicAckAsync(delivery.DeliveryTag, multiple: false, Arg.Any<CancellationToken>());
        await consumerChannel.DidNotReceive().BasicNackAsync(
            Arg.Any<ulong>(),
            Arg.Any<bool>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
        var warning = logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ShouldHaveSingleItem();
        warning.Exception.ShouldBeSameAs(dbException);
        warning.Message.ShouldContain("hit a transient database failure and is retried");
    }

    [Fact]
    public async Task HandleAsync_WrappedTransientDbException_PublishesRetryWithSameAttemptAndAcknowledgesOnce()
    {
        // arrange
        var request = new EnrichmentRequested(new MovieId(43), Attempt: 1);
        var exception = new InvalidOperationException(
            "outer failure",
            new AggregateException(new InvalidOperationException("sibling"), new FakeDbException(isTransient: true)));
        var publishChannel = NewOpenPublishChannel();
        var consumer = NewConsumer(exception, publishChannel, new RecordingLogger<EnrichmentConsumer>());
        var consumerChannel = Substitute.For<IChannel>();
        var delivery = NewDelivery(request);

        // act
        await InvokeHandleAsync(consumer, consumerChannel, delivery);

        // assert
        await publishChannel.Received(1).BasicPublishAsync(
            RabbitMqTopology.ExchangeName,
            RabbitMqTopology.RetryRoutingKey,
            mandatory: true,
            Arg.Any<BasicProperties>(),
            Arg.Is<ReadOnlyMemory<byte>>(body => DeserializeRequest(body) == request),
            Arg.Any<CancellationToken>());
        await consumerChannel.Received(1).BasicAckAsync(delivery.DeliveryTag, multiple: false, Arg.Any<CancellationToken>());
        await consumerChannel.DidNotReceive().BasicNackAsync(
            Arg.Any<ulong>(),
            Arg.Any<bool>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_NonTransientDbException_DeadLettersWithoutPublishing()
    {
        // arrange
        var request = new EnrichmentRequested(new MovieId(44), Attempt: 1);
        var publishChannel = NewOpenPublishChannel();
        var consumer = NewConsumer(new FakeDbException(isTransient: false), publishChannel, new RecordingLogger<EnrichmentConsumer>());
        var consumerChannel = Substitute.For<IChannel>();
        var delivery = NewDelivery(request);

        // act
        await InvokeHandleAsync(consumer, consumerChannel, delivery);

        // assert
        await publishChannel.DidNotReceive().BasicPublishAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<bool>(),
            Arg.Any<BasicProperties>(),
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<CancellationToken>());
        await consumerChannel.Received(1).BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, Arg.Any<CancellationToken>());
        await consumerChannel.DidNotReceive().BasicAckAsync(
            Arg.Any<ulong>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_TransientDbExceptionWhenRetryPublishFails_DeadLettersAndLogsBothExceptions()
    {
        // arrange
        var request = new EnrichmentRequested(new MovieId(45), Attempt: 2);
        var dbException = new FakeDbException(isTransient: true);
        var publishException = new InvalidOperationException("broker unavailable");
        var publishChannel = NewOpenPublishChannel();
        publishChannel.BasicPublishAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<BasicProperties>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask(Task.FromException(publishException)));
        var logger = new RecordingLogger<EnrichmentConsumer>();
        var consumer = NewConsumer(dbException, publishChannel, logger);
        var consumerChannel = Substitute.For<IChannel>();
        var delivery = NewDelivery(request);

        // act
        await InvokeHandleAsync(consumer, consumerChannel, delivery);

        // assert
        await consumerChannel.Received(1).BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, Arg.Any<CancellationToken>());
        await consumerChannel.DidNotReceive().BasicAckAsync(
            Arg.Any<ulong>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
        var error = logger.Entries.Where(entry => entry.Level == LogLevel.Error).ShouldHaveSingleItem();
        var aggregate = error.Exception.ShouldBeOfType<AggregateException>();
        aggregate.InnerExceptions.ShouldContain(dbException);
        aggregate.InnerExceptions.ShouldContain(publishException);
    }

    private static EnrichmentRequested? DeserializeRequest(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<EnrichmentRequested>(body.Span, SerializerOptions);

    private static IChannel NewOpenPublishChannel()
    {
        var channel = Substitute.For<IChannel>();
        channel.IsOpen.Returns(true);
        return channel;
    }

    private static EnrichmentConsumer NewConsumer(
        Exception handlerException,
        IChannel publishChannel,
        ILogger<EnrichmentConsumer> logger)
    {
        var rabbit = Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions
        {
            HostName = "localhost",
            Prefetch = 1,
            RetryDelay = TimeSpan.FromMinutes(2),
        });
        var enrichment = Microsoft.Extensions.Options.Options.Create(new EnrichmentOptions
        {
            MaxAttempts = 3,
            ClaimLease = TimeSpan.FromMinutes(1),
        });
        var owner = new RabbitMqConnectionOwner(rabbit);
        var connection = Substitute.For<IConnection>();
        connection.IsOpen.Returns(true);
        connection.CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>())
            .Returns(publishChannel);
        var connectionField = typeof(RabbitMqConnectionOwner).GetField("connection", BindingFlags.Instance | BindingFlags.NonPublic);
        connectionField.ShouldNotBeNull();
        connectionField.SetValue(owner, connection);

        var topology = new RabbitMqTopology(owner, rabbit, enrichment);
        var declaredField = typeof(RabbitMqTopology).GetField("declared", BindingFlags.Instance | BindingFlags.NonPublic);
        if (declaredField is not null)
        {
            declaredField.SetValue(topology, true);
        }

        var handler = Substitute.For<ICommandHandler<ProcessEnrichmentCommand, ProcessEnrichmentOutcome>>();
        handler.HandleAsync(Arg.Any<ProcessEnrichmentCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ProcessEnrichmentOutcome>(handlerException));
        var services = new ServiceCollection();
        services.AddSingleton(handler);
        var provider = services.BuildServiceProvider();
        return new EnrichmentConsumer(
            owner,
            topology,
            new RabbitMqEnrichmentQueuePublisher(topology, owner),
            provider.GetRequiredService<IServiceScopeFactory>(),
            rabbit,
            Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions { Enabled = false }),
            new RabbitMqThumbnailQueuePublisher(topology, owner),
            logger,
            NoOpLiveness.Instance,
            TimeProvider.System);
    }

    private static BasicDeliverEventArgs NewDelivery(EnrichmentRequested request)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(request, SerializerOptions);
        return new BasicDeliverEventArgs(
            "test",
            1,
            false,
            RabbitMqTopology.ExchangeName,
            RabbitMqTopology.RequestedQueue,
            new BasicProperties(),
            body,
            CancellationToken.None);
    }

    private static async Task InvokeHandleAsync(EnrichmentConsumer consumer, IChannel channel, BasicDeliverEventArgs delivery)
    {
        var method = typeof(EnrichmentConsumer).GetMethod("HandleAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        method.ShouldNotBeNull();
        var invocation = method.Invoke(consumer, [channel, delivery, CancellationToken.None]);
        invocation.ShouldNotBeNull();
        await (Task)invocation;
    }

    private sealed class FakeDbException(bool isTransient) : DbException("simulated database failure")
    {
        public override bool IsTransient => isTransient;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add(new LogEntry(logLevel, exception, formatter(state, exception)));
    }

    private sealed record LogEntry(LogLevel Level, Exception? Exception, string Message);

    private sealed class NoOpLiveness : IWorkerLiveness
    {
        public static readonly NoOpLiveness Instance = new();

        public bool IsListening => false;

        public void MarkListening()
        {
            // tests that do not observe liveness still construct a consumer
        }

        public void MarkStopped()
        {
            // tests that do not observe liveness still construct a consumer
        }
    }
}
