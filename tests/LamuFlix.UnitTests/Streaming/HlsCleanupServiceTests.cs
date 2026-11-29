// ReSharper disable once RedundantUsingDirective -- Enumerable.Count on the received calls needs System.Linq.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using NSubstitute;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsCleanupServiceTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task StartAsync_RunsCleanupImmediatelyAndEveryMinute()
    {
        // arrange
        var conversion = Substitute.For<IStreamConversionService>();
        var clock = new ManualTimeProvider(StartedAt);
        using var hosted = new HlsCleanupService(conversion, clock);
        var ct = TestContext.Current.CancellationToken;

        // act
        await hosted.StartAsync(ct);
        var immediate = await CallCountAsync(conversion, 1, ct);
        await hosted.StopAsync(ct);
        await hosted.StartAsync(ct);
        await clock.WaitForPendingTimerAsync(ct);
        clock.Advance(TimeSpan.FromMinutes(1));
        var observed = await CallCountAsync(conversion, immediate + 2, ct);
        await hosted.StopAsync(ct);

        // assert
        immediate.ShouldBeGreaterThanOrEqualTo(1);
        observed.ShouldBeGreaterThanOrEqualTo(immediate + 2);
    }

    [Fact]
    public async Task StartAsync_SurvivesTransientCleanupFailure()
    {
        // arrange
        var conversion = Substitute.For<IStreamConversionService>();
        var calls = 0;
        conversion.CleanupAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            calls++;
            return calls == 1
                ? Task.FromException(new IOException("transient lock"))
                : Task.CompletedTask;
        });
        var clock = new ManualTimeProvider(StartedAt);
        using var hosted = new HlsCleanupService(conversion, clock);
        var ct = TestContext.Current.CancellationToken;

        // act
        await hosted.StartAsync(ct);
        await clock.WaitForPendingTimerAsync(ct);
        clock.Advance(TimeSpan.FromMinutes(1));
        var observed = await CallCountAsync(conversion, 2, ct);
        await hosted.StopAsync(ct);

        // assert
        observed.ShouldBeGreaterThanOrEqualTo(2);
    }

    private static async Task<int> CallCountAsync(
        IStreamConversionService conversion,
        int expected,
        CancellationToken cancellationToken)
    {
        var observed = 0;
        for (var attempt = 0; attempt < 250; attempt++)
        {
            observed = conversion.ReceivedCalls().Count();
            if (observed >= expected)
            {
                break;
            }

            await Task.Delay(20, cancellationToken);
        }

        return observed;
    }
}
