using System;
using System.Collections.Generic;
using System.Text;

namespace LamuFlix.Core.Features.Recommendations;

internal sealed class OutsideLibraryLibraryIndex
{
    private readonly HashSet<int> tmdbIds = [];
    private readonly Dictionary<int, HashSet<string>> titlesByYear = [];

    public OutsideLibraryLibraryIndex(IReadOnlyList<OutsideLibraryMovieIdentity> library)
    {
        foreach (var movie in library)
        {
            if (movie.TmdbId is { } tmdbId)
            {
                tmdbIds.Add(tmdbId);
                continue;
            }

            if (movie.ReleaseYear is not { } year)
            {
                continue;
            }

            if (!titlesByYear.TryGetValue(year, out var titles))
            {
                titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                titlesByYear.Add(year, titles);
            }

            titles.Add(NormalizeTitle(movie.Title));
        }
    }

    public bool HasTmdbId(int tmdbId) => tmdbIds.Contains(tmdbId);

    public bool Contains(int tmdbId, string title, int? releaseYear)
    {
        if (HasTmdbId(tmdbId))
        {
            return true;
        }

        return releaseYear is { } year
            && titlesByYear.TryGetValue(year, out var titles)
            && titles.Contains(NormalizeTitle(title));
    }

    private static string NormalizeTitle(string? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        var composed = value.Normalize(NormalizationForm.FormC).Trim();
        var builder = new StringBuilder(composed.Length);
        var pendingSpace = false;
        foreach (var character in composed)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}