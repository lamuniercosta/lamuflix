using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.RabbitMq;
using LamuFlix.Tests.Common;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;

namespace LamuFlix.IntegrationTests;

internal sealed record ConsumedMessage(
    byte[] Body,
    IDictionary<string, object?> Headers,
    bool Persistent);

internal sealed class RabbitMqProbe(RabbitMqFixture fixture) : IAsyncLifetime
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    // Absence checks ("nothing arrives") poll for this window instead of Bound.
    // Proving a zero by outlasting the 30 s Bound cost every such assertion 30 s.
    private static readonly TimeSpan QuietWindow = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private IConnection? connection;
    private readonly SemaphoreSlim gate = new(1, 1);

    public async ValueTask InitializeAsync() => await RequireConnectionAsync();

    public async ValueTask DisposeAsync()
    {
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        gate.Dispose();
    }

    private async Task<IChannel> OpenChannelAsync(CancellationToken cancellationToken) =>
        await (await RequireConnectionAsync()).CreateChannelAsync(cancellationToken: cancellationToken);

    public async Task DeclarePassiveExchangeAsync(string exchange, CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.ExchangeDeclarePassiveAsync(exchange, cancellationToken: cancellationToken);
    }

    public async Task DeclareExchangeAsync(
        string exchange,
        string exchangeType,
        bool durable,
        CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.ExchangeDeclareAsync(
            exchange,
            exchangeType,
            durable: durable,
            autoDelete: false,
            cancellationToken: cancellationToken);
    }

    public async Task DeclareAsync(
        string queue,
        bool durable,
        IDictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.QueueDeclareAsync(
            queue,
            durable: durable,
            exclusive: false,
            autoDelete: false,
            arguments: arguments,
            cancellationToken: cancellationToken);
    }

    public async Task<QueueDeclareOk> DeclarePassiveAsync(string queue, CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        return await channel.QueueDeclarePassiveAsync(queue, cancellationToken: cancellationToken);
    }

    public async Task<uint> PollMessageCountAsync(string queue, CancellationToken cancellationToken) =>
        await PollMessageCountWithinAsync(queue, Bound, cancellationToken);

    // Returns the first non-zero count seen within the quiet window, or 0 when the
    // queue stayed empty for the whole window.
    public async Task<uint> PollQuietMessageCountAsync(string queue, CancellationToken cancellationToken) =>
        await PollMessageCountWithinAsync(queue, QuietWindow, cancellationToken);

    private async Task<uint> PollMessageCountWithinAsync(
        string queue,
        TimeSpan bound,
        CancellationToken cancellationToken)
    {
        var clock = TimeProvider.System;
        var deadline = clock.GetUtcNow() + bound;
        uint count = 0;
        while (clock.GetUtcNow() < deadline)
        {
            count = (await DeclarePassiveAsync(queue, cancellationToken)).MessageCount;
            if (count > 0)
            {
                return count;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return count;
    }

    public async Task PublishAsync(string routingKey, byte[] body, CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.BasicPublishAsync(
            RabbitMqTopology.ExchangeName,
            routingKey,
            mandatory: true,
            basicProperties: new BasicProperties { Persistent = true },
            body: body,
            cancellationToken: cancellationToken);
    }

    public async Task PublishUnroutableAsync(byte[] body, CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.BasicPublishAsync(
            RabbitMqTopology.ExchangeName,
            "no-such-routing-key",
            mandatory: true,
            basicProperties: new BasicProperties { Persistent = true },
            body: body,
            cancellationToken: cancellationToken);
    }

    public async Task<BasicGetResult?> PollGetAsync(string queue, CancellationToken cancellationToken) =>
        await PollGetMatchingAsync(queue, _ => true, cancellationToken);

    // Returns the first message seen within the quiet window, or null when the queue
    // stayed empty for the whole window.
    public async Task<BasicGetResult?> PollQuietGetAsync(string queue, CancellationToken cancellationToken) =>
        await PollGetMatchingWithinAsync(queue, _ => true, QuietWindow, cancellationToken);

    public async Task<BasicGetResult?> PollGetMatchingAsync(
        string queue,
        Func<BasicGetResult, bool> accept,
        CancellationToken cancellationToken) =>
        await PollGetMatchingWithinAsync(queue, accept, Bound, cancellationToken);

    private async Task<BasicGetResult?> PollGetMatchingWithinAsync(
        string queue,
        Func<BasicGetResult, bool> accept,
        TimeSpan bound,
        CancellationToken cancellationToken)
    {
        var clock = TimeProvider.System;
        var deadline = clock.GetUtcNow() + bound;
        while (clock.GetUtcNow() < deadline)
        {
            await using var channel = await OpenChannelAsync(cancellationToken);
            var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken: cancellationToken);
            if (result is not null && accept(result))
            {
                return result;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return null;
    }

    public async Task<Dictionary<string, BasicGetResult>> PollGetAllAsync(
        string queue,
        IReadOnlySet<string> keys,
        Func<BasicGetResult, string> keyOf,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, BasicGetResult>(StringComparer.Ordinal);
        var clock = TimeProvider.System;
        var deadline = clock.GetUtcNow() + Bound;
        while (found.Count < keys.Count && clock.GetUtcNow() < deadline)
        {
            await using var channel = await OpenChannelAsync(cancellationToken);
            var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken: cancellationToken);
            if (result is not null)
            {
                var key = keyOf(result);
                if (keys.Contains(key))
                {
                    found[key] = result;
                }
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return found;
    }

    public async Task<ConsumedMessage?> PollConsumeAsync(
        string queue,
        Func<ConsumedMessage, bool> accept,
        CancellationToken cancellationToken)
    {
        var clock = TimeProvider.System;
        var deadline = clock.GetUtcNow() + Bound;
        await using var channel = await OpenChannelAsync(cancellationToken);
        var received = new TaskCompletionSource<ConsumedMessage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rejected = new List<ulong>();
        var settlement = new object();
        var settled = false;
        ulong? matchedTag = null;
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            var snapshot = Snapshot(delivery);
            lock (settlement)
            {
                // ReSharper disable once AccessToModifiedClosure // shared with the settling code under the same lock
                if (settled)
                {
                    return Task.CompletedTask;
                }

                if (accept(snapshot))
                {
                    matchedTag ??= delivery.DeliveryTag;
                    received.TrySetResult(snapshot);
                }
                else
                {
                    rejected.Add(delivery.DeliveryTag);
                }
            }

            return Task.CompletedTask;
        };
        var tag = await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken);
        try
        {
            while (clock.GetUtcNow() < deadline)
            {
                var remaining = deadline - clock.GetUtcNow();
                var wait = remaining < PollInterval ? remaining : PollInterval;
                if (wait <= TimeSpan.Zero)
                {
                    break;
                }

                var completed = await Task.WhenAny(received.Task, Task.Delay(wait, cancellationToken));
                if (completed == received.Task)
                {
                    return await received.Task;
                }
            }

            return received.Task.IsCompleted ? await received.Task : null;
        }
        finally
        {
            if (channel.IsOpen)
            {
                await channel.BasicCancelAsync(tag, cancellationToken: CancellationToken.None);
                ulong? accepted;
                ulong[] rejectedTags;
                lock (settlement)
                {
                    settled = true;
                    accepted = matchedTag;
                    rejectedTags = [.. rejected];
                }

                if (accepted is { } acceptedTag)
                {
                    await channel.BasicAckAsync(acceptedTag, multiple: false, CancellationToken.None);
                }

                foreach (var rejectedTag in rejectedTags)
                {
                    await channel.BasicNackAsync(rejectedTag, multiple: false, requeue: true, CancellationToken.None);
                }
            }
        }
    }

    private static ConsumedMessage Snapshot(BasicDeliverEventArgs delivery) =>
        new(
            delivery.Body.ToArray(),
            delivery.BasicProperties.Headers is { } headers
                ? new Dictionary<string, object?>(headers, StringComparer.Ordinal)
                : new Dictionary<string, object?>(StringComparer.Ordinal),
            delivery.BasicProperties.Persistent);

    public async Task DrainAsync(string queue, CancellationToken cancellationToken, TimeSpan? bound = null)
    {
        var effectiveBound = bound ?? Bound;
        var clock = TimeProvider.System;
        var deadline = clock.GetUtcNow() + effectiveBound;
        while (clock.GetUtcNow() < deadline)
        {
            await using var channel = await OpenChannelAsync(cancellationToken);
            var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken: cancellationToken);
            if (result is null)
            {
                return;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        var remaining = await DeclarePassiveAsync(queue, cancellationToken);
        if (remaining.MessageCount > 0)
        {
            throw new TimeoutException(
                $"DrainAsync timed out with {remaining.MessageCount} message(s) remaining in queue '{queue}'.");
        }
    }

    private async Task<IConnection> RequireConnectionAsync()
    {
        if (connection is not null)
        {
            return connection;
        }

        await gate.WaitAsync();
        try
        {
            connection ??= await fixture.CreateConnectionAsync();
            return connection;
        }
        finally
        {
            gate.Release();
        }
    }
}