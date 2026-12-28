using System;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Adapters;

public sealed class TmdbCallPacer(TimeProvider timeProvider, TimeSpan interval)
{
    public static TimeSpan DefaultInterval => TimeSpan.FromMilliseconds(50);

    private readonly object gate = new();
    private DateTimeOffset nextSlot = DateTimeOffset.MinValue;

    public static TmdbCallPacer Disabled => new(TimeProvider.System, TimeSpan.Zero);

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        if (interval <= TimeSpan.Zero)
        {
            return;
        }

        DateTimeOffset slot;
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            slot = now > nextSlot ? now : nextSlot;
            nextSlot = slot + interval;
        }

        var delay = slot - timeProvider.GetUtcNow();
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, timeProvider, cancellationToken);
        }
    }
}
