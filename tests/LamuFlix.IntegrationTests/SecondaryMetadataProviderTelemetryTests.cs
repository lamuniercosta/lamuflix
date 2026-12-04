using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SecondaryMetadataProviderCollection.Name)]
public sealed class SecondaryMetadataProviderTelemetryTests(SecondaryMetadataProviderProbe probe)
    : IClassFixture<SecondaryMetadataProviderProbe>, IAsyncLifetime
{
    private const string DurationInstrumentName = "lamuflix.enrichment.duration";
    private const string ProviderTagKey = "provider";
    private const string TmdbProviderValue = "tmdb";

    public ValueTask InitializeAsync()
    {
        probe.Reset();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task FindAsync_FindingLookup_RecordsTheElapsedSecondsWithTheTmdbProviderTag()
    {
        // arrange
        probe.StubFoundLookup();
        using var lookup = new ControlledLookup(probe, TimeSpan.FromSeconds(1.25), cancelAtBoundary: false);
        using var metrics = new SecondaryMetricCapture(DurationInstrumentName);

        // act
        _ = await lookup.FindAsync(TestContext.Current.CancellationToken);

        // assert
        AssertExactlyOneProviderDuration(metrics.Measurements, 1.25);
    }

    private static void AssertExactlyOneProviderDuration(IReadOnlyList<CapturedMeasurement> measurements, double expectedSeconds)
    {
        var measured = measurements.ShouldHaveSingleItem();
        measured.Instrument.Name.ShouldBe(DurationInstrumentName);
        measured.Value.ShouldBe(expectedSeconds);
        var tag = measured.Tags.ShouldHaveSingleItem();
        tag.Key.ShouldBe(ProviderTagKey);
        tag.Value.ShouldBe(TmdbProviderValue);
    }

    private sealed class ControlledLookup : IDisposable
    {
        private readonly TimeSpan elapsedAtBoundary;
        private readonly bool cancelAtBoundary;
        private readonly ControlledTimeProvider clock = new(SecondaryMetadataProviderProbe.FixedNow);
        private readonly CancellationTokenSource boundaryCancellation = new();
        private readonly HttpClient httpClient;
        private int boundaryReached;

        public ControlledLookup(SecondaryMetadataProviderProbe probe, TimeSpan elapsedAtBoundary, bool cancelAtBoundary)
        {
            this.elapsedAtBoundary = elapsedAtBoundary;
            this.cancelAtBoundary = cancelAtBoundary;
            httpClient = GuardedHttpClientFactory.Create(
                new TransportBoundary(AdvanceAtBoundary)
                {
                    InnerHandler = new SocketsHttpHandler(),
                },
                baseAddress: new Uri(string.Concat(probe.ApiBaseUrl, "/")));
            Provider = new TmdbMetadataProvider(
                httpClient,
                Options.Create(new TmdbOptions
                {
                    Enabled = true,
                    ApiKey = SecondaryMetadataProviderProbe.SentinelApiKey,
                    BaseUrl = probe.ApiBaseUrl,
                }),
                Options.Create(new OmdbOptions()),
                clock,
                NullLogger<TmdbMetadataProvider>.Instance,
                new SecondaryMetadataProviderHealthState());
        }

        private TmdbMetadataProvider Provider { get; }

        public Task<MetadataLookupResult> FindAsync(CancellationToken ct) =>
            Provider.FindAsync(
                new MetadataLookup("The Matrix", null),
                cancelAtBoundary ? boundaryCancellation.Token : ct);

        public void Dispose()
        {
            httpClient.Dispose();
            boundaryCancellation.Dispose();
        }

        private void AdvanceAtBoundary()
        {
            if (Interlocked.Exchange(ref boundaryReached, 1) != 0)
            {
                return;
            }

            clock.Advance(elapsedAtBoundary);
            if (cancelAtBoundary)
            {
                boundaryCancellation.Cancel();
            }
        }
    }

    private sealed class TransportBoundary(Action onBoundary) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onBoundary();
            cancellationToken.ThrowIfCancellationRequested();
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class ControlledTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset utcNow;
        private long timestamp;

        public ControlledTimeProvider(DateTimeOffset utcNow) => this.utcNow = utcNow;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref timestamp);

        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref timestamp, elapsed.Ticks);
    }
}
