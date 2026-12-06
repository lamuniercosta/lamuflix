using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Endpoints;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api;

internal sealed class OutsideLibraryChoiceSchemaTransformer : IOpenApiSchemaTransformer
{
    private const string ChoicePropertyName = "choice";

    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (context.JsonTypeInfo.Type != typeof(SetOutsideLibraryChoiceRequest)
            || schema.Properties?[ChoicePropertyName] is not OpenApiSchema choice)
        {
            return Task.CompletedTask;
        }

        choice.Type = JsonSchemaType.String;
        choice.Enum =
        [
            JsonValue.Create("liked"),
            JsonValue.Create("watched"),
            JsonValue.Create("notInterested"),
        ];
        return Task.CompletedTask;
    }
}
