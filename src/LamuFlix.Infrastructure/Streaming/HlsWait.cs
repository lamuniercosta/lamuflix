using System;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Streaming;

internal interface IConcurrencyGate
{
    int Active { get; }

    Task WaitAsync(CancellationToken cancellationToken);

    bool TryWait();

    void Release();
}

internal sealed class SemaphoreConcurrencyGate(int capacity) : IConcurrencyGate
{
    private readonly SemaphoreSlim slots = new(capacity, capacity);

    public int Active => capacity - slots.CurrentCount;

    public Task WaitAsync(CancellationToken cancellationToken) => slots.WaitAsync(cancellationToken);

    public bool TryWait() => slots.Wait(0);

    public void Release() => slots.Release();
}

internal static class HlsWait
{
    // TimeProvider-backed delay: the test clock can advance it deterministically without sleeps.
    public static async Task DelayAsync(
        TimeSpan delay,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var timer = timeProvider.CreateTimer(CompleteTimer, completion, delay, Timeout.InfiniteTimeSpan);
        await using var registration = cancellationToken.Register(CancelTimer, completion);
        await completion.Task.ConfigureAwait(false);
    }

    private static void CompleteTimer(object? state)
    {
        if (state is TaskCompletionSource completion)
        {
            completion.TrySetResult();
        }
    }

    private static void CancelTimer(object? state)
    {
        if (state is TaskCompletionSource completion)
        {
            completion.TrySetCanceled();
        }
    }

    // Returns true on timeout; caller cancellation always throws OperationCanceledException.
    public static async Task<(bool TimedOut, T? Result)> WaitWithTimeoutAsync<T>(
        Task<T> task,
        TimeSpan timeout,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (task.IsCompleted)
        {
            return (false, await task.WaitAsync(cancellationToken).ConfigureAwait(false));
        }

        try
        {
            var result = await task.WaitAsync(timeout, timeProvider, cancellationToken).ConfigureAwait(false);
            return (false, result);
        }
        catch (TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (true, default);
        }
    }
}
