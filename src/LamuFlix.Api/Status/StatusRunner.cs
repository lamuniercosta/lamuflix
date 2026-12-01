using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Api.Status;

public sealed class StatusRunner(
    IEnumerable<IStatusCheck> checks,
    TimeProvider timeProvider,
    StatusResponseMetadata metadata)
{
    private static readonly TimeSpan CheapTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LiveTimeout = TimeSpan.FromSeconds(5);

    private readonly IStatusCheck[] ordered = [.. checks.OrderBy(check => check.Order)];
    private readonly object liveGate = new();
    private Task<StatusResponse>? liveRun;

    public Task<StatusResponse> RunCheapAsync(CancellationToken ct) =>
        RunAsync(StatusKind.Cheap, CheapTimeout, ct);

    public Task<StatusResponse> RunLiveAsync(CancellationToken ct)
    {
        lock (liveGate)
        {
            if (liveRun is { IsCompleted: false } inFlight)
            {
                return inFlight;
            }

            liveRun = RunAsync(StatusKind.Live, LiveTimeout, ct);
            return liveRun;
        }
    }

    private async Task<StatusResponse> RunAsync(
        StatusKind kind,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var results = await Task.WhenAll(ordered
            .Where(check => check.Kind == kind)
            .Select(check => RunOneAsync(check, timeout, ct)));
        return new StatusResponse(results, timeProvider.GetUtcNow(), metadata.Version, metadata.Commit, metadata.KeySet);
    }

    private async Task<StatusCheck> RunOneAsync(
        IStatusCheck check,
        TimeSpan timeout,
        CancellationToken ct)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var timer = timeProvider.CreateTimer(
            static state =>
            {
                if (state is CancellationTokenSource source)
                {
                    source.Cancel();
                }
            },
            timeoutSource,
            timeout,
            Timeout.InfiniteTimeSpan);
        try
        {
            return await check.RunAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failed(
                check,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "The check timed out after {0:0} seconds.",
                    timeout.TotalSeconds));
        }
        catch (Exception)
        {
            return Failed(check, "The check could not be completed.");
        }
    }

    private static StatusCheck Failed(IStatusCheck check, string summary) =>
        new(check.Name, check.Kind, StatusState.Failing, summary, check.Fix);
}
