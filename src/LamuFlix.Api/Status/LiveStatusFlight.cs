using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace LamuFlix.Api.Status;

public sealed class LiveStatusFlight(
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    StatusResponseMetadata metadata)
{
    private static readonly TimeSpan LiveTimeout = TimeSpan.FromSeconds(5);

    private readonly object gate = new();
    private Task<StatusResponse>? flight;

    public async Task<StatusResponse> RunAsync(CancellationToken callerCt)
    {
        Task<StatusResponse> active;
        lock (gate)
        {
            if (flight is { IsCompleted: false } inFlight)
            {
                active = inFlight;
            }
            else
            {
                active = RunSharedAsync();
                flight = active;
            }
        }

        return await active.WaitAsync(callerCt);
    }

    private async Task<StatusResponse> RunSharedAsync()
    {
        var scope = scopes.CreateScope();
        try
        {
            var checks = scope.ServiceProvider.GetRequiredService<System.Collections.Generic.IEnumerable<IStatusCheck>>();
            var results = await Task.WhenAll(checks
                .Where(check => check.Kind == StatusKind.Live)
                .OrderBy(check => check.Order)
                .Select(check => RunOneAsync(check)));
            return new StatusResponse(results, timeProvider.GetUtcNow(), metadata.Version, metadata.Commit, metadata.KeySet);
        }
        finally
        {
            scope.Dispose();
            ClearFlight();
        }
    }

    private async Task<StatusCheck> RunOneAsync(IStatusCheck check)
    {
        using var timeoutSource = new CancellationTokenSource();
        await using var timer = timeProvider.CreateTimer(
            static state =>
            {
                if (state is CancellationTokenSource source)
                {
                    source.Cancel();
                }
            },
            timeoutSource,
            LiveTimeout,
            Timeout.InfiniteTimeSpan);
        try
        {
            return await check.RunAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            return new StatusCheck(check.Name, check.Kind, StatusState.Failing, "The check timed out after 5 seconds.", check.Fix);
        }
        catch (Exception)
        {
            return new StatusCheck(check.Name, check.Kind, StatusState.Failing, "The check could not be completed.", check.Fix);
        }
    }

    private void ClearFlight()
    {
        lock (gate)
        {
            if (flight is { IsCompleted: true })
            {
                flight = null;
            }
        }
    }
}
