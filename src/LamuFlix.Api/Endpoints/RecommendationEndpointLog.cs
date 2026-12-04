using Microsoft.Extensions.Logging;

namespace LamuFlix.Api.Endpoints;

internal static partial class RecommendationEndpointLog
{
    [LoggerMessage(
        EventId = 580101,
        Level = LogLevel.Information,
        Message = "Outside-library recommendations skipped reason=tmdb-disabled")]
    internal static partial void TmdbDisabled(ILogger logger);
}
