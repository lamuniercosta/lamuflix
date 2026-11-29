using Microsoft.Extensions.Logging;

namespace LamuFlix.Api.Endpoints;

internal static partial class StreamEndpointLog
{
    [LoggerMessage(
        EventId = 575101,
        Level = LogLevel.Warning,
        Message = "HLS request authorization denied movieId={MovieId} route={Route}")]
    internal static partial void AuthorizationDenied(ILogger logger, int movieId, string route);

    [LoggerMessage(
        EventId = 575102,
        Level = LogLevel.Information,
        Message = "HLS request waiting movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} cause={Cause}")]
    internal static partial void Waiting(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        string cause);

    [LoggerMessage(
        EventId = 575103,
        Level = LogLevel.Information,
        Message = "HLS request served movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} media={Media}")]
    internal static partial void Served(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        string media);
}
