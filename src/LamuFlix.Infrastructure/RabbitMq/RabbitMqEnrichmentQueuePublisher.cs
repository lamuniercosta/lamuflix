using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using RabbitMQ.Client;

namespace LamuFlix.Infrastructure.RabbitMq;

public sealed class RabbitMqEnrichmentQueuePublisher : IEnrichmentQueue
{
    private static readonly ActivitySource Source = new(TelemetryConstants.ActivitySourceName);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly IReadOnlyDictionary<string, object?> NoAdditions =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    private readonly RabbitMqTopology topology;
    private readonly RabbitMqConnectionOwner owner;

    public RabbitMqEnrichmentQueuePublisher(RabbitMqTopology topology, RabbitMqConnectionOwner owner)
    {
        this.topology = topology;
        this.owner = owner;
    }

    public Task EnqueueAsync(EnrichmentRequested message, CancellationToken ct) =>
        PublishAsync(message, RabbitMqTopology.RequestedRoutingKey, ct);

    public Task EnqueueAsync(MarkedTitleRecommendationRequested message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PublishCoreAsync(
            null,
            RabbitMqTopology.MarkedTitleRequestedRoutingKey,
            Serialize(message),
            NoAdditions,
            ct);
    }

    public Task EnqueueAsync(FeaturesRequested message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PublishCoreAsync(
            message.MovieId,
            EnrichmentRouting.FeaturesRequestedRoutingKey,
            Serialize(message),
            NoAdditions,
            ct);
    }

    public Task PublishAsync(EnrichmentRequested message, string routingKey, CancellationToken ct) =>
        PublishAsync(message, routingKey, NoAdditions, ct);

    public Task PublishAsync(
        MarkedTitleRecommendationRequested message,
        string routingKey,
        IReadOnlyDictionary<string, object?> additionalHeaders,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ValidatePublish(routingKey, additionalHeaders);
        return PublishCoreAsync(null, routingKey, Serialize(message), additionalHeaders, ct);
    }

    public async Task PublishAsync(
        FeaturesRequested message,
        string routingKey,
        IReadOnlyDictionary<string, object?> additionalHeaders,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ValidatePublish(routingKey, additionalHeaders);

        await PublishCoreAsync(message.MovieId, routingKey, Serialize(message), additionalHeaders, ct);
    }

    public async Task PublishAsync(
        EnrichmentRequested message,
        string routingKey,
        IReadOnlyDictionary<string, object?> additionalHeaders,
        CancellationToken ct,
        int? expirationMilliseconds = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        ValidatePublish(routingKey, additionalHeaders);

        await PublishCoreAsync(
            message.MovieId,
            routingKey,
            Serialize(message),
            additionalHeaders,
            ct,
            expirationMilliseconds);
    }

    public Task PublishRawAsync(
        ReadOnlyMemory<byte> body,
        string routingKey,
        IReadOnlyDictionary<string, object?> additionalHeaders,
        CancellationToken ct)
    {
        ValidatePublish(routingKey, additionalHeaders);

        return PublishCoreAsync(null, routingKey, body, additionalHeaders, ct);
    }

    private async Task PublishCoreAsync(
        MovieId? movieId,
        string routingKey,
        ReadOnlyMemory<byte> body,
        IReadOnlyDictionary<string, object?> additionalHeaders,
        CancellationToken ct,
        int? expirationMilliseconds = null)
    {
        await topology.EnsureDeclaredAsync(ct);

        // ReSharper disable once ExplicitCallerInfoArgument - the span name is a telemetry contract, not the caller member name.
        using var activity = Source.StartActivity(
            TelemetryConstants.EnrichmentEnqueue,
            ActivityKind.Producer);
        if (movieId is { } id)
        {
            activity?.SetTag(TelemetryConstants.MovieId, id.Value);
        }

        var headers = new Dictionary<string, object?>(StringComparer.Ordinal);
        TraceContextCarrier.Inject(headers, activity?.Context);
        foreach (var (key, value) in additionalHeaders)
        {
            headers[key] = value;
        }

        var properties = new BasicProperties
        {
            Persistent = true,
            Headers = headers,
            Expiration = expirationMilliseconds?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        var connection = await owner.GetAsync(ct);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            ct);
        await channel.BasicPublishAsync(
            RabbitMqTopology.ExchangeName,
            routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);
    }

    // ReSharper disable once ParameterOnlyUsedForPreconditionCheck.Local - both parameters are validated here so invalid publishes fail fast at this single entry point.
    private static void ValidatePublish(string routingKey, IReadOnlyDictionary<string, object?> additionalHeaders)
    {
        ArgumentException.ThrowIfNullOrEmpty(routingKey);
        ArgumentNullException.ThrowIfNull(additionalHeaders);
        EnsureUsableHeaders(additionalHeaders);
    }

    private static void EnsureUsableHeaders(IReadOnlyDictionary<string, object?> additionalHeaders)
    {
        foreach (var (key, value) in additionalHeaders)
        {
            if (value is null)
            {
                throw new ArgumentException(
                    $"Header '{key}' must not carry a null value.",
                    nameof(additionalHeaders));
            }

            if (IsReservedHeader(key))
            {
                throw new ArgumentException(
                    $"Header '{key}' is owned by the publisher or the broker and cannot be supplied.",
                    nameof(additionalHeaders));
            }
        }
    }

    private static bool IsReservedHeader(string key) =>
        key is TraceContextCarrier.TraceParentHeader or TraceContextCarrier.TraceStateHeader
        || key.Equals("x-death", StringComparison.Ordinal)
        || key.StartsWith("x-first-death-", StringComparison.Ordinal);

    private static ReadOnlyMemory<byte> Serialize<TMessage>(TMessage message) =>
        JsonSerializer.SerializeToUtf8Bytes(message, SerializerOptions);
}
