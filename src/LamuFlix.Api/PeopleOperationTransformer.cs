using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api;

internal sealed class PeopleOperationTransformer : IOpenApiOperationTransformer
{
    private const string GetPeopleOperationId = "GetPeople";
    private const string ActorRole = "actor";

    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        if (!string.Equals(operation.OperationId, GetPeopleOperationId, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "role",
            In = ParameterLocation.Query,
            Required = true,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = [JsonValue.Create(ActorRole)],
            },
        });
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "search",
            In = ParameterLocation.Query,
            Required = false,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MaxLength = 200,
            },
        });
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "limit",
            In = ParameterLocation.Query,
            Required = false,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Default = JsonValue.Create(8),
                Minimum = "1",
                Maximum = "50",
            },
        });
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "actorIds",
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
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "movieId",
            In = ParameterLocation.Query,
            Required = false,
            Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
        });
        return Task.CompletedTask;
    }
}
