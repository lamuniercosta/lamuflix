using System;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Enrichment;

public sealed class OutboxRelayWakeSignal : IDisposable
{
    private readonly object gate = new();
    private TaskCompletionSource<bool> wake = NewSource();
    private bool pending;
    private bool disposed;

    public void Notify()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            pending = true;
            wake.TrySetResult(true);
        }
    }

    public bool TryConsume()
    {
        lock (gate)
        {
            if (!pending)
            {
                return false;
            }

            pending = false;
            if (wake.Task.IsCompleted)
            {
                wake = NewSource();
            }

            return true;
        }
    }

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource<bool> source;
        lock (gate)
        {
            source = wake;
            if (pending)
            {
                pending = false;
                wake = NewSource();
            }
        }

        await source.Task.WaitAsync(cancellationToken);
        lock (gate)
        {
            if (ReferenceEquals(wake, source))
            {
                pending = false;
                wake = NewSource();
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
        }
    }

    private static TaskCompletionSource<bool> NewSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
