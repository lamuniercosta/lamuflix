using System;
using System.Threading;
using LamuFlix.Api.Status;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LamuFlix.Api.Endpoints;

internal static class StatusEndpoints
{
    internal static RouteGroupBuilder MapStatusEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet("/status", static async (StatusRunner runner, CancellationToken ct) =>
                TypedResults.Ok(await runner.RunCheapAsync(ct)))
            .WithName("GetStatus")
            .WithSummary("Report cheap status checks for every dependency.")
            .Produces<StatusResponse>();

        api.MapPost("/status/live", static async (LiveStatusFlight flight, CancellationToken ct) =>
                TypedResults.Ok(await flight.RunAsync(ct)))
            .WithName("RunLiveStatusChecks")
            .WithSummary("Run live status checks without metered provider calls.")
            .Produces<StatusResponse>();

        return api;
    }
}
