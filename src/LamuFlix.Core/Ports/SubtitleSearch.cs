using System.Collections.Generic;

namespace LamuFlix.Core.Ports;

public enum SubtitleSearchInputKind
{
    MovieHash = 0,
    ImdbId = 1,
    TmdbId = 2,
    TitleAndYear = 3,
}

public static class SubtitleSearchCapabilities
{
    public static IReadOnlyList<SubtitleSearchInputKind> All { get; } =
        [
            SubtitleSearchInputKind.MovieHash,
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ];

    public static IReadOnlyList<SubtitleSearchInputKind> None { get; } = [];
}

public sealed record SubtitleSearch(
    string? MovieHash,
    long FileSize,
    string? Title,
    IReadOnlyList<string> PreferredLanguages)
{
    public string ProviderId { get; init; } = string.Empty;

    public IReadOnlyList<SubtitleSearchInputKind> Capabilities { get; init; } = SubtitleSearchCapabilities.None;

    public string? ImdbId { get; init; }

    public int? TmdbId { get; init; }
}
