using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record SubtitleTrack(
    string Id,
    string Label,
    string Language,
    bool IsDefault,
    string? Provider = null,
    string? ReleaseName = null)
{
    public SubtitleTrack WithProvenance(SubtitleDownloadProvenance? provenance) =>
        this with
        {
            Provider = NullIfBlank(provenance?.ProviderId),
            ReleaseName = NullIfBlank(provenance?.ReleaseName),
        };

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
