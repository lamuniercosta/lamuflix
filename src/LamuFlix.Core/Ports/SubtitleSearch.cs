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
    // ReSharper disable UnusedAutoPropertyAccessor.Global - Port contract populated for provider implementations selecting behavior from the request.
    public string ProviderId { get; init; } = string.Empty;

    public IReadOnlyList<SubtitleSearchInputKind> Capabilities { get; init; } = SubtitleSearchCapabilities.None;
    // ReSharper restore UnusedAutoPropertyAccessor.Global

    public string? ImdbId { get; init; }

    public int? TmdbId { get; init; }

    public int? Year { get; init; }
}
