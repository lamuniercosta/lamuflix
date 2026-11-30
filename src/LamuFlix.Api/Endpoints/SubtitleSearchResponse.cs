using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api.Endpoints;

// ReSharper disable NotAccessedPositionalProperty.Global // Serialized by System.Text.Json as the wire shape, never read in code
internal sealed record SubtitleSearchCandidateDto(
    string CandidateId,
    string Language,
    string ReleaseName,
    int MatchPercent,
    int DownloadCount,
    string ProviderId);

internal sealed record SubtitleQuotaDto(int? RemainingDownloads, DateTimeOffset? ResetAtUtc);

internal sealed record SubtitleDownloadAvailabilityDto(bool Enabled, string Reason);

internal sealed record SubtitleProviderOutcomeDto(
    string ProviderId,
    string State,
    string Reason,
    SubtitleQuotaDto? Quota);

internal sealed record SubtitleSearchResponse(
    SubtitleSearchCandidateDto[] Candidates,
    SubtitleQuotaDto Quota,
    SubtitleDownloadAvailabilityDto DownloadAvailability,
    SubtitleProviderOutcomeDto[] Providers);
// ReSharper restore NotAccessedPositionalProperty.Global

internal sealed class SubtitleProviderProblemDetailsSchemaTransformer : IOpenApiSchemaTransformer
{
    private const string ProvidersPropertyName = "providers";

    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (context.JsonTypeInfo.Type != typeof(ProblemDetails))
        {
            return Task.CompletedTask;
        }

        schema.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        schema.Properties[ProvidersPropertyName] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = CreateProviderOutcomeSchema(),
        };
        return Task.CompletedTask;
    }

    private static OpenApiSchema CreateProviderOutcomeSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["providerId"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["state"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["reason"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["quota"] = new OpenApiSchema
            {
                AnyOf =
                [
                    new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
                        {
                            ["remainingDownloads"] = new OpenApiSchema { Type = JsonSchemaType.Integer },
                            ["resetAtUtc"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date-time" },
                        },
                    },
                    new OpenApiSchema { Type = JsonSchemaType.Null },
                ],
            },
        },
    };
}

internal static class SubtitleProviderOutcomeWire
{
    internal static SubtitleProviderOutcomeDto[] Map(IEnumerable<SubtitleProviderOutcome> outcomes) =>
        [.. outcomes.Select(outcome => new SubtitleProviderOutcomeDto(
            outcome.ProviderId,
            SubtitleProviderOutcomeNames.State(outcome.State),
            SubtitleProviderOutcomeNames.Reason(outcome.Reason),
            outcome.Quota is null
                ? null
                : new SubtitleQuotaDto(outcome.Quota.RemainingDownloads, outcome.Quota.ResetAtUtc)))];

    internal static object[] Extension(IEnumerable<SubtitleProviderOutcome> outcomes) =>
        [.. Map(outcomes).Select(outcome => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["providerId"] = outcome.ProviderId,
            ["state"] = outcome.State,
            ["reason"] = outcome.Reason,
            ["quota"] = outcome.Quota is null
                ? null
                : new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["remainingDownloads"] = outcome.Quota.RemainingDownloads,
                    ["resetAtUtc"] = outcome.Quota.ResetAtUtc,
                },
        })];
}
