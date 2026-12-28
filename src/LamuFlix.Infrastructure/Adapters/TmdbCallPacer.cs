using System;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Adapters;

public sealed class TmdbCallPacer(TimeProvider timeProvider, TimeSpan interval)
{
    private static readonly TimeSpan MaximumInterval = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan MinimumPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaximumPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RecoveryStep = TimeSpan.FromSeconds(30);

    public static TimeSpan DefaultInterval => TimeSpan.FromMilliseconds(50);

    private readonly object gate = new();
    private readonly TimeSpan baseInterval = interval;
    private TimeSpan currentInterval = interval;
    private DateTimeOffset lastSlowdownAt = DateTimeOffset.MinValue;
    private DateTimeOffset? lastThrottledAt;
    private DateTimeOffset nextSlot = DateTimeOffset.MinValue;
    private DateTimeOffset pausedUntil = DateTimeOffset.MinValue;

    public static TmdbCallPacer Disabled => new(TimeProvider.System, TimeSpan.Zero);

    internal TimeSpan CurrentInterval
    {
        get
        {
            lock (gate)
            {
                return currentInterval;
            }
        }
    }

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        if (baseInterval <= TimeSpan.Zero)
        {
            return;
        }

        DateTimeOffset slot;
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            Recover(now);
            slot = Latest(now, nextSlot, pausedUntil);
            nextSlot = slot + currentInterval;
        }

        var delay = slot - timeProvider.GetUtcNow();
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, timeProvider, cancellationToken);
        }
    }

    public void ReportThrottled(DateTimeOffset callStartedAt, TimeSpan? retryAfter)
    {
        if (baseInterval <= TimeSpan.Zero)
        {
            return;
        }

        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            Recover(now);
            var pause = ClampPause(retryAfter);
            if (now + pause > pausedUntil)
            {
                pausedUntil = now + pause;
            }

            lastThrottledAt = now;
            if (callStartedAt > lastSlowdownAt)
            {
                currentInterval = Doubled(currentInterval);
                lastSlowdownAt = now;
            }
        }
    }

    private void Recover(DateTimeOffset now)
    {
        if (lastThrottledAt is not { } throttledAt)
        {
            return;
        }

        var steps = (long)((now - throttledAt) / RecoveryStep);
        if (steps <= 0)
        {
            return;
        }

        for (var step = 0; step < steps; step++)
        {
            currentInterval = Halved(currentInterval);
        }

        lastThrottledAt = throttledAt + TimeSpan.FromTicks(steps * RecoveryStep.Ticks);
    }

    private TimeSpan Halved(TimeSpan value)
    {
        var halved = TimeSpan.FromTicks(value.Ticks / 2);
        return halved < baseInterval ? baseInterval : halved;
    }

    private TimeSpan Doubled(TimeSpan value)
    {
        var doubled = TimeSpan.FromTicks(value.Ticks * 2);
        var cap = baseInterval > MaximumInterval ? baseInterval : MaximumInterval;
        return doubled > cap ? cap : doubled;
    }

    private static TimeSpan ClampPause(TimeSpan? retryAfter)
    {
        var pause = retryAfter ?? MinimumPause;
        if (pause < MinimumPause)
        {
            return MinimumPause;
        }

        return pause > MaximumPause ? MaximumPause : pause;
    }

    private static DateTimeOffset Latest(DateTimeOffset first, DateTimeOffset second, DateTimeOffset third)
    {
        var latest = first > second ? first : second;
        return third > latest ? third : latest;
    }
}
