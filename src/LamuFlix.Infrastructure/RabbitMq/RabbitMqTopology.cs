using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace LamuFlix.Infrastructure.RabbitMq;

public sealed class RabbitMqTopology(
    RabbitMqConnectionOwner owner,
    IOptions<RabbitMqOptions> rabbitMq,
    IOptions<EnrichmentOptions> enrichment)
{
    public const string ExchangeName = "lamuflix.enrichment";
    public const string RequestedQueue = "enrichment.requested";
    public const string RetryQueue = "enrichment.retry";
    public const string DeadLetterQueue = "enrichment.dead-letter";
    public const string QuotaDeferredQueue = "enrichment.quota-deferred";
    public const string MarkedTitleRequestedQueue = "marked-title.recommendations.requested";
    public const string MarkedTitleRetryQueue = "marked-title.recommendations.retry";
    public const string MarkedTitleDeadLetterQueue = "marked-title.recommendations.dead-letter";
    public const string RequestedRoutingKey = "requested";
    public const string RetryRoutingKey = "retry";
    public const string DeadLetterRoutingKey = "dead-letter";
    public const string QuotaDeferredRoutingKey = "quota-deferred";
    public const string MarkedTitleRequestedRoutingKey = "marked-title.recommendations.requested";
    public const string MarkedTitleRetryRoutingKey = "marked-title.recommendations.retry";
    public const string MarkedTitleDeadLetterRoutingKey = "marked-title.recommendations.dead-letter";
    public const string FeaturesRequestedQueue = "features.requested";
    public const string FeaturesRetryQueue = "features.retry";
    public const string FeaturesDeadLetterQueue = "features.dead-letter";
    public const string ThumbnailQueue = "thumbnail";
    public const string ThumbnailDeadLetterQueue = "thumbnail.dead-letter";
    public const string ThumbnailRoutingKey = "thumbnail";
    public const string ThumbnailDeadLetterRoutingKey = "thumbnail.dead-letter";
    private const string QueueTypeArgument = "x-queue-type";
    private const string SingleActiveConsumerArgument = "x-single-active-consumer";
    private const string QuorumQueueType = "quorum";
    private const string DeadLetterStrategyAtLeastOnce = "at-least-once";
    private const string OverflowRejectPublish = "reject-publish";

    private static readonly TimeSpan[] DeclareRetryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
    ];

    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile bool declared;

    public async Task EnsureDeclaredAsync(CancellationToken cancellationToken)
    {
        if (declared)
        {
            return;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (declared)
            {
                return;
            }

            await ExecuteWithClusterRetryAsync(
                token => DeclareAsync(token),
                cancellationToken);
            declared = true;
        }
        finally
        {
            gate.Release();
        }
    }

    public static IDictionary<string, object?> RequestedArguments(int maxAttempts)
    {
        var arguments = QuorumDeadLetterArguments(DeadLetterRoutingKey);
        arguments["x-delivery-limit"] = maxAttempts;
        return arguments;
    }

    public static IDictionary<string, object?> RetryArguments(int retryDelayMilliseconds)
    {
        var arguments = QuorumDeadLetterArguments(RequestedRoutingKey);
        arguments["x-message-ttl"] = retryDelayMilliseconds;
        return arguments;
    }

    private static IDictionary<string, object?> QuotaDeferredArguments() =>
        QuorumDeadLetterArguments(RequestedRoutingKey);

    private static IDictionary<string, object?> MarkedTitleRequestedArguments(int maxAttempts) =>
        WithDeadLetterRoutingKey(RequestedArguments(maxAttempts), MarkedTitleDeadLetterRoutingKey);

    private static IDictionary<string, object?> MarkedTitleRetryArguments(int retryDelayMilliseconds) =>
        WithDeadLetterRoutingKey(RetryArguments(retryDelayMilliseconds), MarkedTitleRequestedRoutingKey);

    public static IDictionary<string, object?> FeaturesRequestedArguments(int maxAttempts) =>
        WithDeadLetterRoutingKey(RequestedArguments(maxAttempts), EnrichmentRouting.FeaturesDeadLetterRoutingKey);

    public static IDictionary<string, object?> FeaturesRetryArguments(int retryDelayMilliseconds) =>
        WithDeadLetterRoutingKey(RetryArguments(retryDelayMilliseconds), EnrichmentRouting.FeaturesRequestedRoutingKey);

    public static IDictionary<string, object?> DeadLetterArguments() =>
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [QueueTypeArgument] = QuorumQueueType,
        };

    public static IDictionary<string, object?> ThumbnailRequestedArguments() =>
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [QueueTypeArgument] = QuorumQueueType,
            [SingleActiveConsumerArgument] = true,
            ["x-dead-letter-exchange"] = ExchangeName,
            ["x-dead-letter-routing-key"] = ThumbnailDeadLetterRoutingKey,
        };

    public static int RetryDelayMilliseconds(RabbitMqOptions options) =>
        checked((int)Math.Round(options.RetryDelay.TotalMilliseconds, MidpointRounding.AwayFromZero));

    private static IDictionary<string, object?> QuorumDeadLetterArguments(string deadLetterRoutingKey) =>
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [QueueTypeArgument] = QuorumQueueType,
            ["x-dead-letter-exchange"] = ExchangeName,
            ["x-dead-letter-routing-key"] = deadLetterRoutingKey,
            ["x-dead-letter-strategy"] = DeadLetterStrategyAtLeastOnce,
            ["x-overflow"] = OverflowRejectPublish,
        };

    private static IDictionary<string, object?> WithDeadLetterRoutingKey(
        IDictionary<string, object?> arguments,
        string routingKey)
    {
        arguments["x-dead-letter-routing-key"] = routingKey;
        return arguments;
    }

    private async Task DeclareAsync(CancellationToken cancellationToken)
    {
        var connection = await owner.GetAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            ExchangeName,
            ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await DeclareQueueAsync(channel, RequestedQueue, RequestedArguments(enrichment.Value.MaxAttempts), cancellationToken);
        await DeclareQueueAsync(channel, RetryQueue, RetryArguments(RetryDelayMilliseconds(rabbitMq.Value)), cancellationToken);
        await DeclareQueueAsync(channel, DeadLetterQueue, DeadLetterArguments(), cancellationToken);
        await DeclareQueueAsync(channel, QuotaDeferredQueue, QuotaDeferredArguments(), cancellationToken);
        await DeclareQueueAsync(
            channel,
            MarkedTitleRequestedQueue,
            MarkedTitleRequestedArguments(enrichment.Value.MaxAttempts),
            cancellationToken);
        await DeclareQueueAsync(
            channel,
            MarkedTitleRetryQueue,
            MarkedTitleRetryArguments(RetryDelayMilliseconds(rabbitMq.Value)),
            cancellationToken);
        await DeclareQueueAsync(channel, MarkedTitleDeadLetterQueue, DeadLetterArguments(), cancellationToken);
        await DeclareQueueAsync(
            channel,
            FeaturesRequestedQueue,
            FeaturesRequestedArguments(enrichment.Value.MaxAttempts),
            cancellationToken);
        await DeclareQueueAsync(
            channel,
            FeaturesRetryQueue,
            FeaturesRetryArguments(RetryDelayMilliseconds(rabbitMq.Value)),
            cancellationToken);
        await DeclareQueueAsync(channel, FeaturesDeadLetterQueue, DeadLetterArguments(), cancellationToken);
        await DeclareQueueAsync(channel, ThumbnailQueue, ThumbnailRequestedArguments(), cancellationToken);
        await DeclareQueueAsync(channel, ThumbnailDeadLetterQueue, DeadLetterArguments(), cancellationToken);

        await channel.QueueBindAsync(RequestedQueue, ExchangeName, RequestedRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(RetryQueue, ExchangeName, RetryRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(DeadLetterQueue, ExchangeName, DeadLetterRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            QuotaDeferredQueue,
            ExchangeName,
            QuotaDeferredRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            MarkedTitleRequestedQueue,
            ExchangeName,
            MarkedTitleRequestedRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            MarkedTitleRetryQueue,
            ExchangeName,
            MarkedTitleRetryRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            MarkedTitleDeadLetterQueue,
            ExchangeName,
            MarkedTitleDeadLetterRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            FeaturesRequestedQueue,
            ExchangeName,
            EnrichmentRouting.FeaturesRequestedRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            FeaturesRetryQueue,
            ExchangeName,
            EnrichmentRouting.FeaturesRetryRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            FeaturesDeadLetterQueue,
            ExchangeName,
            EnrichmentRouting.FeaturesDeadLetterRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            ThumbnailQueue,
            ExchangeName,
            ThumbnailRoutingKey,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            ThumbnailDeadLetterQueue,
            ExchangeName,
            ThumbnailDeadLetterRoutingKey,
            cancellationToken: cancellationToken);
    }

    public static bool IsClusterNotFormed(Exception failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("541", StringComparison.OrdinalIgnoreCase)
                || current.Message.Contains("cluster_not_formed", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsNotFound(Exception failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is OperationInterruptedException interrupted
                && interrupted.ShutdownReason is { ReplyCode: 404 })
            {
                return true;
            }
        }

        return false;
    }

    public static async Task ExecuteWithClusterRetryAsync(
        Func<CancellationToken, Task> declare,
        CancellationToken cancellationToken,
        TimeSpan[]? retryDelays = null)
    {
        var delays = retryDelays ?? DeclareRetryDelays;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await declare(cancellationToken);
                return;
            }
            catch (Exception failure)
                when (attempt <= delays.Length
                    && IsClusterNotFormed(failure)
                    && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(delays[attempt - 1], cancellationToken);
            }
        }
    }

    private static async Task DeclareQueueAsync(
        IChannel channel,
        string queue,
        IDictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        await channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: arguments,
            cancellationToken: cancellationToken);
    }
}