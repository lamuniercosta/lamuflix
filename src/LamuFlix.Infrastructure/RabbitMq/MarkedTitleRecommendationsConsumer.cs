using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace LamuFlix.Infrastructure.RabbitMq;

public sealed class MarkedTitleRecommendationsConsumer(
    RabbitMqConnectionOwner owner,
    RabbitMqTopology topology,
    RabbitMqEnrichmentQueuePublisher publisher,
    IServiceScopeFactory scopes,
    IOptions<EnrichmentOptions> options,
    ILogger<MarkedTitleRecommendationsConsumer> logger) : BackgroundService
{
    private const string FailureCategoryHeader = "x-lamuflix-failure-category";
    private const string FailureReasonHeader = "x-lamuflix-failure-reason";
    private const string NonRetryableReason = "non_retryable";
    private const string MaxAttemptsExhaustedReason = "max_attempts_exhausted";
    private const string RetryReason = "retry";
    private static readonly ActivitySource Source = new(TelemetryConstants.ActivitySourceName);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    private readonly ConsumerDrain drain = new();
    private IChannel? channel;
    private string? consumerTag;
    private CancellationToken hostShutdown;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await topology.EnsureDeclaredAsync(stoppingToken);
                var connection = await owner.GetAsync(stoppingToken);
                var active = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                channel = active;
                try
                {
                    await active.BasicQosAsync(0, 1, global: false, stoppingToken);
                    var consumer = new AsyncEventingBasicConsumer(active);
                    consumer.ReceivedAsync += (_, delivery) =>
                        drain.Track(() => HandleAsync(active, delivery, stoppingToken));
                    consumerTag = await active.BasicConsumeAsync(
                        RabbitMqTopology.MarkedTitleRequestedQueue,
                        autoAck: false,
                        consumer,
                        stoppingToken);

                    var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    Task SignalShutdown(object? sender, ShutdownEventArgs args)
                    {
                        _ = sender;
                        _ = args;
                        shutdown.TrySetResult();
                        return Task.CompletedTask;
                    }

                    active.ChannelShutdownAsync += SignalShutdown;
                    connection.ConnectionShutdownAsync += SignalShutdown;
                    try
                    {
                        await using (stoppingToken.Register(
                                         static state => { if (state is TaskCompletionSource tcs) tcs.TrySetResult(); },
                                         shutdown))
                        {
                            await shutdown.Task;
                        }
                    }
                    finally
                    {
                        active.ChannelShutdownAsync -= SignalShutdown;
                        connection.ConnectionShutdownAsync -= SignalShutdown;
                    }
                }
                finally
                {
                    var tag = consumerTag;
                    consumerTag = null;
                    try
                    {
                        if (tag is null)
                        {
                            await drain.WhenIdleAsync(hostShutdown);
                        }
                        else
                        {
                            await drain.PauseAndDrainAsync(active, tag, hostShutdown);
                        }
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "The marked-title consumer could not drain cleanly");
                    }

                    channel = null;
                    await active.DisposeAsync();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "The marked-title consumer lost its RabbitMQ connection and will reconnect");
            }

            try
            {
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        hostShutdown = cancellationToken;
        await base.StopAsync(cancellationToken);
        if (ExecuteTask is { IsCompleted: true } && channel is { IsOpen: true })
        {
            await channel.CloseAsync(cancellationToken: CancellationToken.None);
        }
    }

    private async Task HandleAsync(
        IChannel consumerChannel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        var request = Read(delivery.Body);
        if (request is null)
        {
            await consumerChannel.BasicNackAsync(delivery.DeliveryTag, false, false, CancellationToken.None);
            return;
        }

        var parent = TraceContextCarrier.ExtractContext(delivery.BasicProperties.Headers);
        using var activity = Source.StartActivity(
            "marked_title.recommendations.process",
            ActivityKind.Consumer,
            parent);
        activity?.SetTag("lamuflix.marked_tmdb_id", request.TmdbId);
        try
        {
            var result = await DispatchAsync(request, stoppingToken);
            if (result.Failure is { } failure)
            {
                await RetryOrDeadLetterAsync(consumerChannel, delivery, request, failure);
                return;
            }

            if (result.Applied || result.Skipped)
            {
                logger.LogInformation(
                    "Marked-title recommendations for {TmdbId} {Outcome}",
                    request.TmdbId,
                    result.Applied ? "replaced" : "skipped");
            }

            await consumerChannel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await consumerChannel.BasicNackAsync(delivery.DeliveryTag, false, true, CancellationToken.None);
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            activity?.SetTag(TelemetryConstants.ErrorType, exception.GetType().Name);
            logger.LogError(
                exception,
                "Marked-title recommendations for {TmdbId} attempt {Attempt} failed unexpectedly and are dead-lettered",
                request.TmdbId,
                request.Attempt);
            await consumerChannel.BasicNackAsync(delivery.DeliveryTag, false, false, CancellationToken.None);
        }
    }

    private async Task<MarkedTitleRecommendationProcessResult> DispatchAsync(
        MarkedTitleRecommendationRequested request,
        CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<MarkedTitleRecommendationProcessor>();
        return await processor.FetchAndReplaceAsync(request.TmdbId, cancellationToken);
    }

    private async Task RetryOrDeadLetterAsync(
        IChannel consumerChannel,
        BasicDeliverEventArgs delivery,
        MarkedTitleRecommendationRequested request,
        EnrichmentFailureCategory failure)
    {
        var decision = EnrichmentRetryPolicy.Decide(failure, request.Attempt, options.Value.MaxAttempts);
        var terminal = decision is null;
        var routingKey = terminal
            ? RabbitMqTopology.MarkedTitleDeadLetterRoutingKey
            : RabbitMqTopology.MarkedTitleRetryRoutingKey;
        var headers = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [FailureCategoryHeader] = failure.Code,
            [FailureReasonHeader] = terminal
                ? failure.IsRetryable ? MaxAttemptsExhaustedReason : NonRetryableReason
                : RetryReason,
        };
        var next = new MarkedTitleRecommendationRequested(
            request.TmdbId,
            decision?.NextAttempt ?? request.Attempt);

        logger.LogInformation(
            "Marked-title recommendations for {TmdbId} attempt {Attempt} classified {Category} and routed to {RoutingKey}",
            request.TmdbId,
            request.Attempt,
            failure.Code,
            routingKey);
        await publisher.PublishAsync(next, routingKey, headers, CancellationToken.None);
        await consumerChannel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None);
    }

    private static MarkedTitleRecommendationRequested? Read(ReadOnlyMemory<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<MarkedTitleRecommendationRequested>(body.Span, SerializerOptions)
                is { TmdbId: > 0 } request
                ? request
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
