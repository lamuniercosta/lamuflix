using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace LamuFlix.Api;

internal sealed class StreamProblemOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var (status, title, type) in Catalog(operation.OperationId))
        {
            if (operation.Responses is null
                || !operation.Responses.TryGetValue(status, out var response)
                || response is not OpenApiResponse concrete)
            {
                continue;
            }

            concrete.Description = $"{title} ({type})";
        }

        return Task.CompletedTask;
    }

    private static (string Status, string Title, string Type)[] Catalog(string? operationId) => operationId switch
    {
        "StreamMovie" =>
        [("409", StreamProblemCatalog.HlsRequiredTitle, StreamProblemCatalog.HlsRequiredType)],
        "GetHlsPlaylist" =>
        [
            ("404", StreamProblemCatalog.NotFoundTitle, StreamProblemCatalog.NotFoundType),
            ("409", StreamProblemCatalog.DirectPlayTitle, StreamProblemCatalog.DirectPlayType),
            ("500", StreamProblemCatalog.GenerationFailedTitle, StreamProblemCatalog.GenerationFailedType),
            ("503", StreamProblemCatalog.PreparingTitle, StreamProblemCatalog.PreparingType),
        ],
        "GetHlsInit" or "GetHlsSegment" =>
        [
            ("404", StreamProblemCatalog.NotFoundTitle, StreamProblemCatalog.NotFoundType),
            ("500", StreamProblemCatalog.GenerationFailedTitle, StreamProblemCatalog.GenerationFailedType),
            ("503", StreamProblemCatalog.BusyTitle, StreamProblemCatalog.BusyType),
        ],
        _ => [],
    };
}
