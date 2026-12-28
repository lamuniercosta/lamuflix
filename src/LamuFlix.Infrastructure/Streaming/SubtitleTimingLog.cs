using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal static partial class SubtitleTimingLog
{
    [LoggerMessage(
        EventId = 576001,
        Level = LogLevel.Information,
        Message = "Subtitle timing started version={Version}")]
    internal static partial void Started(ILogger logger, string version);

    [LoggerMessage(
        EventId = 576002,
        Level = LogLevel.Information,
        Message = "Subtitle timing finished version={Version} kind={Kind} shiftSeconds={ShiftSeconds} correlation={Correlation} rival={Rival} agreeing={Agreeing} seconds={Seconds}")]
    internal static partial void Finished(
        ILogger logger,
        string version,
        string kind,
        double shiftSeconds,
        double correlation,
        double rival,
        int agreeing,
        double seconds);

    [LoggerMessage(
        EventId = 576003,
        Level = LogLevel.Warning,
        Message = "Subtitle timing failed version={Version} errorType={ErrorType}")]
    internal static partial void Failed(ILogger logger, string version, string errorType);

    [LoggerMessage(
        EventId = 576004,
        Level = LogLevel.Warning,
        Message = "Subtitle timing result could not be stored version={Version} errorType={ErrorType}")]
    internal static partial void PersistFailed(ILogger logger, string version, string errorType);

    [LoggerMessage(
        EventId = 576005,
        Level = LogLevel.Warning,
        Message = "Subtitle timing version could not be computed errorType={ErrorType}")]
    internal static partial void KeyFailed(ILogger logger, string errorType);
}
