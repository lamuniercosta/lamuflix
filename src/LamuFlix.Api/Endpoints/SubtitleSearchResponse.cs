using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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
    string ProviderId,
    bool HashMatch);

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

internal sealed record SubtitleProviderSettledEventDto(
    SubtitleProviderOutcomeDto Provider,
    SubtitleSearchCandidateDto[] Candidates,
    SubtitleDownloadAvailabilityDto DownloadAvailability);

internal sealed record SubtitleSearchStreamCompletedDto(int SettledProviderCount);
// ReSharper restore NotAccessedPositionalProperty.Global

internal sealed class SubtitleSearchStreamSchemaTransformer : IOpenApiDocumentTransformer
{
    private const string SearchPath = "/api/movies/{id}/subtitles/search";
    private const string SuccessStatus = "200";
    private const string JsonContentType = "application/json";
    private const string SseContentType = "text/event-stream";
    private const string IntegerFormat = "int32";
    private const string IntegerPattern = "^-?(?:0|[1-9]\\d*)$";

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        var schemas = document.Components.Schemas;
        schemas[nameof(SubtitleDownloadAvailabilityDto)] = AvailabilitySchema();
        schemas[nameof(SubtitleQuotaDto)] = QuotaSchema();
        schemas[nameof(SubtitleProviderOutcomeDto)] = ProviderOutcomeSchema(document);
        schemas[nameof(SubtitleSearchCandidateDto)] = CandidateSchema();
        schemas[nameof(SubtitleSearchResponse)] = SearchResponseSchema(document);
        schemas[nameof(SubtitleProviderSettledEventDto)] = SettledSchema(document);
        schemas[nameof(SubtitleSearchStreamCompletedDto)] = CompletedSchema();

        if (document.Paths.TryGetValue(SearchPath, out var item)
            && item is OpenApiPathItem path
            && path.Operations is not null
            && path.Operations.TryGetValue(HttpMethod.Get, out var operation)
            && operation.Responses is not null
            && operation.Responses.TryGetValue(SuccessStatus, out var response)
            && response is OpenApiResponse success)
        {
            success.Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
            {
                [JsonContentType] = new OpenApiMediaType
                {
                    Schema = SchemaReference(nameof(SubtitleSearchResponse), document),
                },
                [SseContentType] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema
                    {
                        OneOf =
                        [
                            SchemaReference(nameof(SubtitleProviderSettledEventDto), document),
                            SchemaReference(nameof(SubtitleSearchStreamCompletedDto), document),
                        ],
                    },
                },
            };
        }

        return Task.CompletedTask;
    }

    private static OpenApiSchema AvailabilitySchema() => ObjectSchema(
        ["enabled", "reason"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["enabled"] = new OpenApiSchema { Type = JsonSchemaType.Boolean },
            ["reason"] = new OpenApiSchema { Type = JsonSchemaType.String },
        });

    private static OpenApiSchema QuotaSchema() => ObjectSchema(
        ["remainingDownloads", "resetAtUtc"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["remainingDownloads"] = new OpenApiSchema
            {
                Pattern = IntegerPattern,
                Type = JsonSchemaType.Null | JsonSchemaType.Integer | JsonSchemaType.String,
                Format = IntegerFormat,
            },
            ["resetAtUtc"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Null | JsonSchemaType.String,
                Format = "date-time",
            },
        });

    private static OpenApiSchema ProviderOutcomeSchema(OpenApiDocument document) => ObjectSchema(
        ["providerId", "state", "reason", "quota"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["providerId"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["state"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["reason"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["quota"] = new OpenApiSchema
            {
                OneOf =
                [
                    new OpenApiSchema { Type = JsonSchemaType.Null },
                    SchemaReference(nameof(SubtitleQuotaDto), document),
                ],
            },
        });

    private static OpenApiSchema CandidateSchema() => ObjectSchema(
        [
            "candidateId",
            "language",
            "releaseName",
            "matchPercent",
            "downloadCount",
            "providerId",
            "hashMatch",
        ],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["candidateId"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["language"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["releaseName"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["matchPercent"] = IntegerProperty(),
            ["downloadCount"] = IntegerProperty(),
            ["providerId"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["hashMatch"] = new OpenApiSchema { Type = JsonSchemaType.Boolean },
        });

    private static OpenApiSchema SearchResponseSchema(OpenApiDocument document) => ObjectSchema(
        ["candidates", "quota", "downloadAvailability", "providers"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["candidates"] = ArrayOf(nameof(SubtitleSearchCandidateDto), document),
            ["quota"] = SchemaReference(nameof(SubtitleQuotaDto), document),
            ["downloadAvailability"] = SchemaReference(nameof(SubtitleDownloadAvailabilityDto), document),
            ["providers"] = ArrayOf(nameof(SubtitleProviderOutcomeDto), document),
        });

    private static OpenApiSchema SettledSchema(OpenApiDocument document) => ObjectSchema(
        ["provider", "candidates", "downloadAvailability"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["provider"] = SchemaReference(nameof(SubtitleProviderOutcomeDto), document),
            ["candidates"] = ArrayOf(nameof(SubtitleSearchCandidateDto), document),
            ["downloadAvailability"] = SchemaReference(nameof(SubtitleDownloadAvailabilityDto), document),
        });

    private static OpenApiSchema CompletedSchema() => ObjectSchema(
        ["settledProviderCount"],
        new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["settledProviderCount"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Format = IntegerFormat,
            },
        });

    private static OpenApiSchema IntegerProperty() => new()
    {
        Pattern = IntegerPattern,
        Type = JsonSchemaType.Integer | JsonSchemaType.String,
        Format = IntegerFormat,
    };

    private static OpenApiSchema ArrayOf(string schemaName, OpenApiDocument document) => new()
    {
        Type = JsonSchemaType.Array,
        Items = SchemaReference(schemaName, document),
    };

    private static OpenApiSchema ObjectSchema(
                IEnumerable<string> required,
                Dictionary<string, IOpenApiSchema> properties) => new()
                {
                    Type = JsonSchemaType.Object,
                    Required = new HashSet<string>(required, StringComparer.Ordinal),
                    Properties = properties,
                };

    private static OpenApiSchemaReference SchemaReference(string name, OpenApiDocument document) =>
        new(string.Concat("#/components/schemas/", name), document, externalResource: null);
}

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
                            ["remainingDownloads"] = new OpenApiSchema { Type = JsonSchemaType.Null | JsonSchemaType.Integer },
                            ["resetAtUtc"] = new OpenApiSchema { Type = JsonSchemaType.Null | JsonSchemaType.String, Format = "date-time" },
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
