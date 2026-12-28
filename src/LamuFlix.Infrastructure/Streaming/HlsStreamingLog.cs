using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal static partial class HlsStreamingLog
{
    [LoggerMessage(
        EventId = 575001,
        Level = LogLevel.Debug,
        Message = "HLS index read movieId={MovieId} version={SourceVersion} status={Status}")]
    internal static partial void CuesRead(ILogger logger, int movieId, string sourceVersion, string status);

    [LoggerMessage(
        EventId = 575002,
        Level = LogLevel.Information,
        Message = "HLS scan started movieId={MovieId} version={SourceVersion}")]
    internal static partial void ScanStarted(ILogger logger, int movieId, string sourceVersion);

    [LoggerMessage(
        EventId = 575003,
        Level = LogLevel.Information,
        Message = "HLS scan completed movieId={MovieId} version={SourceVersion} keyframes={KeyframeCount}")]
    internal static partial void ScanCompleted(ILogger logger, int movieId, string sourceVersion, int keyframeCount);

    [LoggerMessage(
        EventId = 575004,
        Level = LogLevel.Warning,
        Message = "HLS scan failed movieId={MovieId} version={SourceVersion} reason={Reason}")]
    internal static partial void ScanFailed(ILogger logger, int movieId, string sourceVersion, string reason);

    [LoggerMessage(
        EventId = 575005,
        Level = LogLevel.Information,
        Message = "HLS run started movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} start={StartSegment}")]
    internal static partial void RunStarted(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        int startSegment);

    [LoggerMessage(
        EventId = 575006,
        Level = LogLevel.Information,
        Message = "HLS run stopped movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} reason={Reason}")]
    internal static partial void RunStopped(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        string reason);

    [LoggerMessage(
        EventId = 575007,
        Level = LogLevel.Warning,
        Message = "HLS run failed movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} exitCode={ExitCode} stderr={StderrTail}")]
    internal static partial void RunFailed(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        int? exitCode,
        string stderrTail);

    [LoggerMessage(
        EventId = 575008,
        Level = LogLevel.Information,
        Message = "HLS storage evicted version={SourceVersion} audio={AudioOrdinal} bytes={Bytes}")]
    internal static partial void StorageEvicted(ILogger logger, string sourceVersion, int audioOrdinal, long bytes);

    [LoggerMessage(
        EventId = 575009,
        Level = LogLevel.Information,
        Message = "HLS idle cleanup version={SourceVersion} audio={AudioOrdinal}")]
    internal static partial void IdleCleanup(ILogger logger, string sourceVersion, int audioOrdinal);

    [LoggerMessage(
        EventId = 575010,
        Level = LogLevel.Information,
        Message = "HLS startup media wipe removed={Directories} sidecarsRetained={Sidecars}")]
    internal static partial void StartupWipe(ILogger logger, int directories, int sidecars);

    [LoggerMessage(
        EventId = 575011,
        Level = LogLevel.Warning,
        Message = "HLS gate full movieId={MovieId} version={SourceVersion} audio={AudioOrdinal}")]
    internal static partial void GateFull(ILogger logger, int movieId, string sourceVersion, int audioOrdinal);

    [LoggerMessage(
        EventId = 575012,
        Level = LogLevel.Debug,
        Message = "HLS segment wait movieId={MovieId} version={SourceVersion} audio={AudioOrdinal} segment={Segment}")]
    internal static partial void SegmentWait(
        ILogger logger,
        int movieId,
        string sourceVersion,
        int audioOrdinal,
        int segment);

    [LoggerMessage(
        EventId = 575013,
        Level = LogLevel.Warning,
        Message = "HLS cleanup pass failed reason={Reason}")]
    internal static partial void CleanupFailed(ILogger logger, string reason);

    [LoggerMessage(
        EventId = 575014,
        Level = LogLevel.Debug,
        Message = "HLS mp4 index read movieId={MovieId} version={SourceVersion} status={Status}")]
    internal static partial void Mp4Read(ILogger logger, int movieId, string sourceVersion, string status);
}
