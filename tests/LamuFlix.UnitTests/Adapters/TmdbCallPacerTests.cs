using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace LamuFlix.UnitTests.Adapters;

public sealed class TmdbCallPacerTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task WaitAsync_ConcurrentWaits_AreSpacedByTheInterval()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TimeSpan.FromMilliseconds(60));
        var ct = TestContext.Current.CancellationToken;
        var waits = Enumerable.Range(0, 4).Select(_ => pacer.WaitAsync(ct)).ToArray();

        // arrange
        waits[0].IsCompleted.ShouldBeTrue();

        // act
        for (var index = 1; index < waits.Length; index++)
        {
            waits[index].IsCompleted.ShouldBeFalse();
            time.Advance(TimeSpan.FromMilliseconds(60));
            await waits[index].WaitAsync(TimeSpan.FromSeconds(10), ct);
        }

        // assert
        waits.All(wait => wait.IsCompleted).ShouldBeTrue();
        time.GetUtcNow().ShouldBe(Start + TimeSpan.FromMilliseconds(180));
    }

    [Fact]
    public async Task WaitAsync_AfterAnIdleGap_DoesNotDelayTheNextCall()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TimeSpan.FromMilliseconds(60));
        var ct = TestContext.Current.CancellationToken;
        await pacer.WaitAsync(ct);
        time.Advance(TimeSpan.FromMilliseconds(200));

        // act
        var waiting = pacer.WaitAsync(ct);

        // assert
        waiting.IsCompleted.ShouldBeTrue();
        await waiting;
    }

    [Fact]
    public async Task WaitAsync_CancelledWhileWaiting_Throws()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TimeSpan.FromSeconds(30));
        var ct = TestContext.Current.CancellationToken;
        await pacer.WaitAsync(ct);
        using var cancellation = new CancellationTokenSource();

        // act
        var waiting = pacer.WaitAsync(cancellation.Token);
        await cancellation.CancelAsync();

        // assert
        await Should.ThrowAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task FindCall_ThroughPacedProvider_NeverTriggersTheFakeProvidersRateLimit()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var handler = new RateLimitedHandler(time);
        var provider = Provider(
            handler,
            new TmdbCallPacer(time, TimeSpan.FromMilliseconds(100)),
            time);
        var ct = TestContext.Current.CancellationToken;
        var calls = Task.WhenAll(
            Enumerable.Range(0, 4).Select(id => provider.GetExternalIdsAsync(100 + id, ct)));

        // act
        for (var step = 0; step < 100 && !calls.IsCompleted; step++)
        {
            time.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(TimeSpan.FromMilliseconds(10), ct);
        }

        var results = await calls.WaitAsync(TimeSpan.FromSeconds(10), ct);

        // assert
        results.All(imdbId => imdbId == new ImdbId("tt0111161")).ShouldBeTrue();
        handler.RateLimitedCount.ShouldBe(0);
        handler.RequestCount.ShouldBe(4);
    }

    [Fact]
    public async Task FindCall_ThroughUnpacedProvider_TriggersTheFakeProvidersRateLimit()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var handler = new RateLimitedHandler(time);
        var provider = Provider(handler, TmdbCallPacer.Disabled, time);

        // act
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(id => provider.GetExternalIdsAsync(200 + id, TestContext.Current.CancellationToken)));

        // assert
        handler.RateLimitedCount.ShouldBeGreaterThan(0);
        results.Any(imdbId => imdbId is null).ShouldBeTrue();
    }

    private static TmdbMetadataProvider Provider(RateLimitedHandler handler, TmdbCallPacer pacer, TimeProvider time) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost:9999/3/") },
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions { Enabled = true, ApiKey = "key" }),
            Microsoft.Extensions.Options.Options.Create(new OmdbOptions()),
            time,
            NullLogger<TmdbMetadataProvider>.Instance,
            new SecondaryMetadataProviderHealthState(),
            pacer);

    private sealed class RateLimitedHandler(TimeProvider time) : HttpMessageHandler
    {
        private static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(80);

        private readonly object gate = new();
        private DateTimeOffset lastRequest = DateTimeOffset.MinValue;

        public int RequestCount { get; private set; }

        public int RateLimitedCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (gate)
            {
                var now = time.GetUtcNow();
                RequestCount++;
                if (now - lastRequest < MinimumGap)
                {
                    RateLimitedCount++;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                    {
                        Content = new StringContent("""{ "status_message": "slow down" }"""),
                    });
                }

                lastRequest = now;
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "id": 123, "imdb_id": "tt0111161" }"""),
            });
        }
    }
}
