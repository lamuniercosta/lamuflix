using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Time.Testing;

namespace LamuFlix.UnitTests.Adapters;

public sealed class TmdbThrottlingHandlerTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SendAsync_TooManyRequests_ReportsTheThrottleWithRetryAfterSeconds()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        using var invoker = Invoker(pacer, time, response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(3)));

        // act
        using var response = await invoker.SendAsync(Request(), ct);
        var waiting = pacer.WaitAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(100));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(3));
        await waiting;
    }

    [Fact]
    public async Task SendAsync_TooManyRequestsWithRetryAfterDate_ReportsTheRemainingTime()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        using var invoker = Invoker(pacer, time, response => response.Headers.RetryAfter = new RetryConditionHeaderValue(Start + TimeSpan.FromSeconds(4)));

        // act
        using var response = await invoker.SendAsync(Request(), ct);
        var waiting = pacer.WaitAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        time.Advance(TimeSpan.FromSeconds(3));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(1));
        await waiting;
    }

    [Fact]
    public async Task SendAsync_TooManyRequestsWithPastRetryAfterDate_UsesTheDefaultPause()
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        var ct = TestContext.Current.CancellationToken;
        using var invoker = Invoker(pacer, time, response => response.Headers.RetryAfter = new RetryConditionHeaderValue(Start - TimeSpan.FromSeconds(1)));

        // act
        using var response = await invoker.SendAsync(Request(), ct);
        var waiting = pacer.WaitAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        time.Advance(TimeSpan.FromMilliseconds(999));
        waiting.IsCompleted.ShouldBeFalse();
        time.Advance(TimeSpan.FromMilliseconds(1));
        await waiting;
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendAsync_NonThrottledStatus_DoesNotReportTheThrottle(HttpStatusCode status)
    {
        // arrange
        var time = new FakeTimeProvider(Start);
        var pacer = new TmdbCallPacer(time, TmdbCallPacer.DefaultInterval);
        using var invoker = Invoker(pacer, time, _ => { }, status);

        // act
        using var response = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(status);
        pacer.CurrentInterval.ShouldBe(TmdbCallPacer.DefaultInterval);
    }

    private static HttpMessageInvoker Invoker(
        TmdbCallPacer pacer,
        TimeProvider time,
        Action<HttpResponseMessage> configure,
        HttpStatusCode status = HttpStatusCode.TooManyRequests)
    {
        var handler = new TmdbThrottlingHandler(pacer, time)
        {
            InnerHandler = new StubHandler(status, configure),
        };
        return new HttpMessageInvoker(handler);
    }

    private static HttpRequestMessage Request() => new(HttpMethod.Get, new Uri("https://example.test/search"));

    private sealed class StubHandler(HttpStatusCode status, Action<HttpResponseMessage> configure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(string.Empty) };
            configure(response);
            return Task.FromResult(response);
        }
    }
}
