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
    private const string GenreIdsPropertyName = "genreIds";
    private const string DirectorIdPropertyName = "directorId";
    private const string ActorIdsPropertyName = "actorIds";
    private const string SortPropertyName = "sort";
    private const string DirectionPropertyName = "direction";
    private const string AddedSortValue = "Added";
    private const string DescendingDirectionValue = "Descending";

    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (context.JsonTypeInfo.Type == typeof(RecommendationRowSeeAllDto))
        {
            TransformSeeAll(schema);
            return Task.CompletedTask;
        }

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

    private static void TransformSeeAll(OpenApiSchema schema)
    {
        if (schema.Properties is null)
        {
            return;
        }

        string[] optionalNames =
        [
            GenreIdsPropertyName,
            DirectorIdPropertyName,
            ActorIdsPropertyName,
            SortPropertyName,
            DirectionPropertyName,
        ];
        foreach (var optional in optionalNames)
        {
            schema.Required?.Remove(optional);
        }

        if (schema.Properties.TryGetValue(SortPropertyName, out var sort)
            && sort is OpenApiSchema sortProperty)
        {
            sortProperty.Type = JsonSchemaType.String;
            sortProperty.Enum = [JsonValue.Create(AddedSortValue)];
        }

        if (schema.Properties.TryGetValue(DirectionPropertyName, out var direction)
            && direction is OpenApiSchema directionProperty)
        {
            directionProperty.Type = JsonSchemaType.String;
            directionProperty.Enum = [JsonValue.Create(DescendingDirectionValue)];
        }
    }

}
