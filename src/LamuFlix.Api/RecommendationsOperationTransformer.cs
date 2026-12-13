using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api;

internal sealed class RecommendationsOperationTransformer : IOpenApiOperationTransformer
{
    private const string GetRecommendationsOperationId = "GetRecommendations";
    private const string GetForYouRecommendationsOperationId = "GetForYouRecommendations";
    private const string GetOutsideLibraryRecommendationsOperationId = "GetOutsideLibraryRecommendations";
    private const string TakeParameterName = "take";
    private const string OffsetParameterName = "offset";
    private const string ExcludeParameterName = "exclude";
    private const string TakeDescription =
        "The inclusive upper bound is the configured RecommendationOptions.CandidatePoolSize, which caps take and does not size any candidate load.";

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        if (string.Equals(operation.OperationId, GetOutsideLibraryRecommendationsOperationId, StringComparison.Ordinal))
        {
            AddOutsideLibraryParameters(operation);
            return Task.CompletedTask;
        }

        if (!IsRecommendationsOperation(operation.OperationId))
        {
            return Task.CompletedTask;
        }

        operation.Parameters ??= [];

        if (!ContainsTakeParameter(operation.Parameters))
        {
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = TakeParameterName,
                In = ParameterLocation.Query,
                Required = false,
                Description = TakeDescription,
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Integer,
                    Default = JsonValue.Create(10),
                    Minimum = "1",
                },
            });
        }

        if (string.Equals(operation.OperationId, GetForYouRecommendationsOperationId, StringComparison.Ordinal))
        {
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = OffsetParameterName,
                In = ParameterLocation.Query,
                Required = false,
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Integer,
                    Default = JsonValue.Create(0),
                    Minimum = "0",
                },
            });
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = ExcludeParameterName,
                In = ParameterLocation.Query,
                Required = false,
                Style = ParameterStyle.Form,
                Explode = true,
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    Items = new OpenApiSchema { Type = JsonSchemaType.Integer },
                },
            });
        }

        return Task.CompletedTask;
    }

    private static void AddOutsideLibraryParameters(OpenApiOperation operation)
    {
        operation.Parameters ??= [];
        AddParameterIfMissing(operation, "page", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Default = JsonValue.Create(1),
            Minimum = "1",
            Description = "Positive Int32 page number. Omitted defaults to 1; repeated, empty or malformed values are rejected with 400.",
        });
        AddParameterIfMissing(operation, "pageSize", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Default = JsonValue.Create(20),
            Minimum = "1",
            Maximum = "100",
            Description = "Items per page, from 1 to 100. Omitted defaults to 20; repeated, empty or malformed values are rejected with 400.",
        });
        AddParameterIfMissing(operation, "sort", new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Default = JsonValue.Create("match"),
            Enum =
            [
                JsonValue.Create("match"),
                JsonValue.Create("title"),
                JsonValue.Create("year"),
            ],
            Description = "Exact lowercase sort token. Omitted defaults to 'match'; repeated, empty or malformed values are rejected with 400.",
        });
        AddParameterIfMissing(operation, "seed", new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Pattern = "^(movie|tmdb):[1-9][0-9]*$",
            },
            Description = "Canonical 'movie:<id>' or 'tmdb:<id>' seed filter with a positive Int32 id. Repeatable: a card matches if it carries any supplied seed. Omitted means no seed filter; empty or malformed values are rejected with 400.",
        }, repeatable: true);
        AddParameterIfMissing(operation, "decade", new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Minimum = "1000",
                Maximum = "9990",
            },
            Description = "Canonical four-digit decade divisible by ten (for example 1990). Repeatable: a card matches if its decade is any supplied decade. Omitted means no decade filter; empty or malformed values are rejected with 400.",
        }, repeatable: true);
    }

    private static void AddParameterIfMissing(OpenApiOperation operation, string name, OpenApiSchema schema, bool repeatable = false)
    {
        var parameters = operation.Parameters ??= [];
        if (ContainsParameter(parameters, name))
        {
            return;
        }

        var parameter = new OpenApiParameter
        {
            Name = name,
            In = ParameterLocation.Query,
            Required = false,
            Schema = schema,
        };
        if (repeatable)
        {
            parameter.Style = ParameterStyle.Form;
            parameter.Explode = true;
        }

        parameters.Add(parameter);
    }

    private static bool ContainsParameter(IList<IOpenApiParameter> parameters, string name) =>
        parameters.OfType<OpenApiParameter>().Any(parameter =>
            string.Equals(parameter.Name, name, StringComparison.Ordinal)
            && parameter.In == ParameterLocation.Query);

    private static bool IsRecommendationsOperation(string? operationId) =>
        string.Equals(operationId, GetRecommendationsOperationId, StringComparison.Ordinal)
        || string.Equals(operationId, GetForYouRecommendationsOperationId, StringComparison.Ordinal);

    private static bool ContainsTakeParameter(IList<IOpenApiParameter> parameters) =>
        parameters.OfType<OpenApiParameter>().Any(static parameter =>
            string.Equals(parameter.Name, TakeParameterName, StringComparison.Ordinal)
            && parameter.In == ParameterLocation.Query);
}
