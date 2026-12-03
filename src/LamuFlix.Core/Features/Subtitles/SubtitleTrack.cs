namespace LamuFlix.Core.Features.Subtitles;

public sealed record SubtitleTrack(
    string Id,
    string Label,
    string Language,
    bool IsDefault,
    string? Provider = null,
    string? ReleaseName = null);
