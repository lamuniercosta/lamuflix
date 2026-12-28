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

    [Fact]
    public async Task ReportThrottled_WithoutRetryAfter_PausesForOneSecond()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        pacer.ReportThrottled(Start, null);

        // act
        var waiting = pacer.WaitAsync(ct);

        // assert
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromMilliseconds(999));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromMilliseconds(1));
        await waiting;
    }

    [Fact]
    public async Task ReportThrottled_WithRetryAfter_PausesForThatLong()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        pacer.ReportThrottled(Start, TimeSpan.FromSeconds(3));

        // act
        var waiting = pacer.WaitAsync(ct);

        // assert
        time.Advance(TimeSpan.FromSeconds(1));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(2));
        await waiting;
    }

    [Fact]
    public async Task ReportThrottled_RetryAfterOverTenSeconds_PausesForTenSeconds()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        pacer.ReportThrottled(Start, TimeSpan.FromSeconds(60));

        // act
        var waiting = pacer.WaitAsync(ct);

        // assert
        time.Advance(TimeSpan.FromSeconds(3));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(7));
        await waiting;
    }

    [Fact]
    public async Task ReportThrottled_ShorterSecondPause_DoesNotShortenTheExistingPause()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        pacer.ReportThrottled(Start, TimeSpan.FromSeconds(5));
        pacer.ReportThrottled(Start, TimeSpan.FromSeconds(1));

        // act
        var waiting = pacer.WaitAsync(ct);

        // assert
        time.Advance(TimeSpan.FromSeconds(1));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(4));
        await waiting;
    }

    [Fact]
    public async Task WaitAsync_CancelledWhilePaused_Throws()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        pacer.ReportThrottled(Start, null);
        using var cancellation = new CancellationTokenSource();

        // act
        var waiting = pacer.WaitAsync(cancellation.Token);
        await cancellation.CancelAsync();

        // assert
        await Should.ThrowAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public void ReportThrottled_SameBurst_DoublesTheSpacingOnce()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);

        // act
        pacer.ReportThrottled(Start, null);
        pacer.ReportThrottled(Start, null);
        pacer.ReportThrottled(Start, null);

        // assert
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public void ReportThrottled_CallStartedAfterTheSlowdown_DoublesTheSpacingAgain()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        pacer.ReportThrottled(Start, null);
        time.Advance(TimeSpan.FromSeconds(2));

        // act
        pacer.ReportThrottled(Start + TimeSpan.FromSeconds(2), null);

        // assert
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public void ReportThrottled_RepeatedBursts_SpacingStopsAt800Milliseconds()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);

        // act
        for (var burst = 1; burst <= 6; burst++)
        {
            pacer.ReportThrottled(Start + TimeSpan.FromSeconds(burst), null);
        }

        // assert
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(800));
    }

    [Fact]
    public async Task WaitAsync_AfterThirtyQuietSeconds_SpacingHalvesUntilTheDefault()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        pacer.ReportThrottled(Start + TimeSpan.FromSeconds(1), null);
        pacer.ReportThrottled(Start + TimeSpan.FromSeconds(2), null);
        pacer.ReportThrottled(Start + TimeSpan.FromSeconds(3), null);
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(400));

        // act
        time.Advance(TimeSpan.FromSeconds(30));
        await pacer.WaitAsync(ct);

        // assert
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(200));

        // act
        time.Advance(TimeSpan.FromSeconds(30));
        await pacer.WaitAsync(ct);

        // assert
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(100));

        // act
        time.Advance(TimeSpan.FromSeconds(30));
        await pacer.WaitAsync(ct);

        // assert
        pacer.CurrentInterval.ShouldBe(TmdbCallPacer.DefaultInterval);

        // act
        time.Advance(TimeSpan.FromSeconds(90));
        await pacer.WaitAsync(ct);

        // assert
        pacer.CurrentInterval.ShouldBe(TmdbCallPacer.DefaultInterval);
    }

    [Fact]
    public async Task ReportThrottled_OnDisabledPacer_IsIgnored()
    {
        // arrange
        var pacer = TmdbCallPacer.Disabled;

        // act
        pacer.ReportThrottled(Start, TimeSpan.FromSeconds(5));
        var waiting = pacer.WaitAsync(TestContext.Current.CancellationToken);

        // assert
        waiting.IsCompleted.ShouldBeTrue();
        await waiting;
        pacer.CurrentInterval.ShouldBe(TimeSpan.Zero);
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
