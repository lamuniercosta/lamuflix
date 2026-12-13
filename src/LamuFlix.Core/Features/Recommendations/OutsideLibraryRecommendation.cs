using System;
using System.Collections.Generic;
using System.Linq;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record OutsideLibrarySeed(string Key, string Title);

public sealed record OutsideLibraryRecommendation
{
    private readonly IReadOnlyList<OutsideLibrarySeed> seeds = [];

    public OutsideLibraryRecommendation(
        int tmdbId,
        string title,
        int? releaseYear,
        string? posterPath,
        string reason,
        IReadOnlyList<OutsideLibrarySeed>? seeds = null)
    {
        TmdbId = tmdbId;
        Title = title;
        ReleaseYear = releaseYear;
        PosterPath = posterPath;
        Reason = reason;
        Seeds = Materialize(seeds);
    }

    public int TmdbId { get; init; }

    public string Title { get; init; }

    public int? ReleaseYear { get; init; }

    public string? PosterPath { get; init; }

    public string Reason { get; init; }

    public IReadOnlyList<OutsideLibrarySeed> Seeds
    {
        get => seeds;
        private init => seeds = Materialize(value);
    }

    public bool Equals(OutsideLibraryRecommendation? other) =>
        other is not null
        && ScalarsEqual(other)
        && Seeds.SequenceEqual(other.Seeds);

    private bool ScalarsEqual(OutsideLibraryRecommendation other) =>
        TmdbId == other.TmdbId
        && string.Equals(Title, other.Title, StringComparison.Ordinal)
        && ReleaseYear == other.ReleaseYear
        && string.Equals(PosterPath, other.PosterPath, StringComparison.Ordinal)
        && string.Equals(Reason, other.Reason, StringComparison.Ordinal);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TmdbId);
        hash.Add(Title, StringComparer.Ordinal);
        hash.Add(ReleaseYear);
        hash.Add(PosterPath, StringComparer.Ordinal);
        hash.Add(Reason, StringComparer.Ordinal);
        foreach (var seed in Seeds)
        {
            hash.Add(seed);
        }

        return hash.ToHashCode();
    }

    private static IReadOnlyList<OutsideLibrarySeed> Materialize(
        IReadOnlyList<OutsideLibrarySeed>? value)
    {
        if (value is null)
        {
            return [];
        }

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract // runtime guard against null entries from oblivious callers
        if (value.Any(seed => seed is null))
        {
            throw new ArgumentException("Seed provenance entries must not be null.", nameof(value));
        }

        return [.. value];
    }
}
