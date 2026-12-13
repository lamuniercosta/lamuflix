using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Endpoints;
using LamuFlix.Core.Features.Recommendations;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api;

internal sealed class RecommendationRowKindSchemaTransformer : IOpenApiSchemaTransformer
{
    private const string KindPropertyName = "kind";

    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (context.JsonTypeInfo.Type != typeof(RecommendationRowDto)
            || schema.Properties?[KindPropertyName] is not OpenApiSchema kind)
        {
            return Task.CompletedTask;
        }

        kind.Type = JsonSchemaType.String;
        kind.Enum =
        [
            .. RecommendationRowKind.List.Select(rowKind => JsonValue.Create(rowKind.Name)),
        ];
        return Task.CompletedTask;
    }
}
