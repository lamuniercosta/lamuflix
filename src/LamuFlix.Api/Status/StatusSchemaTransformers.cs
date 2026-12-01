using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api.Status;

internal sealed class StatusStateSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (context.JsonTypeInfo.Type != typeof(StatusState))
        {
            return Task.CompletedTask;
        }

        schema.Type = JsonSchemaType.String;
        schema.Enum =
        [
            JsonValue.Create(StatusState.Ok.Name),
            JsonValue.Create(StatusState.Warning.Name),
            JsonValue.Create(StatusState.Failing.Name),
            JsonValue.Create(StatusState.Off.Name),
        ];
        return Task.CompletedTask;
    }
}

internal sealed class StatusKindSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (context.JsonTypeInfo.Type != typeof(StatusKind))
        {
            return Task.CompletedTask;
        }

        schema.Type = JsonSchemaType.String;
        schema.Enum =
        [
            JsonValue.Create(StatusKind.Cheap.Name),
            JsonValue.Create(StatusKind.Live.Name),
        ];
        return Task.CompletedTask;
    }
}
