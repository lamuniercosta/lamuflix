namespace LamuFlix.Core.Ports;

public enum SubtitleTimingStatus
{
    Measuring,
    Measured,
    Unclear,
}

public sealed record SubtitleTimingState(SubtitleTimingStatus Status, int DelayMs);

public interface ISubtitleTimingService
{
    /// <summary>Both paths must be fully qualified.</summary>
    SubtitleTimingState GetOrStart(string videoPath, string subtitlePath);
}
