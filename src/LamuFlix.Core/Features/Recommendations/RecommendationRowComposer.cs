using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace LamuFlix.Core.Features.Recommendations;

// ReSharper disable NotAccessedPositionalProperty.Global // Public composed-row contract consumed by the handler, DTO mapping and tests
public sealed record RecommendationComposedRow(
    RecommendationRowKind Kind,
    string Key,
    RecommendationRowSubject? Subject,
    RecommendationSeeAllTarget? SeeAll,
    bool Rewatch,
    IReadOnlyList<RecommendationRowItem> Items);

public sealed record RecommendationOrderedRowStreams(
    IReadOnlyList<RecommendationCandidateRow> BecausePicks,
    IReadOnlyList<RecommendationCandidateRow> BecauseRewatch,
    IReadOnlyList<RecommendationCandidateRow> GenreToWatch,
    IReadOnlyList<RecommendationCandidateRow> GenreLoved,
    IReadOnlyList<RecommendationCandidateRow> Director,
    IReadOnlyList<RecommendationCandidateRow> Actor,
    IReadOnlyList<RecommendationCandidateRow> DecadeLoved);
// ReSharper restore NotAccessedPositionalProperty.Global

public sealed record RecommendationRowFeedInput
{
    public RecommendationCandidateRow? Series { get; init; }

    public IReadOnlyList<RecommendationCandidateRow> BecauseYouLiked { get; init; } = [];

    public RecommendationCandidateRow? Recent { get; init; }

    public RecommendationCandidateRow? Short { get; init; }

    public IReadOnlyList<RecommendationCandidateRow> GenreToWatch { get; init; } = [];

    public RecommendationCandidateRow? HighlyRated { get; init; }

    public RecommendationCandidateRow? RomcomsLoved { get; init; }

    public IReadOnlyList<RecommendationCandidateRow> GenreLoved { get; init; } = [];

    public IReadOnlyList<RecommendationLibraryEntry> Entries { get; init; } = [];

    public IReadOnlyList<RecommendationLibraryEntryIdentities> Identities { get; init; } = [];

    public IReadOnlyList<RecommendationCandidateRow> Director { get; init; } = [];

    public IReadOnlyList<RecommendationCandidateRow> Actor { get; init; } = [];

    public RecommendationCandidateRow? HighestRated { get; init; }

    public IReadOnlyList<RecommendationCandidateRow> DecadeLoved { get; init; } = [];
}

public static class RecommendationRowComposer
{
    private const int MinimumNewFilms = 3;
    private const int MaximumCardsPerRow = 10;

    public static RecommendationOrderedRowStreams OrderAndRoute(
        RecommendationRowFeedInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        var stats = BuildStats(input, cancellationToken);
        var orderedBecause = OrderBecauseYouLiked(PrepareAll(input.BecauseYouLiked, cancellationToken), cancellationToken);
        var genreToWatch = OrderGenreToWatch(input, stats, cancellationToken);
        var genreLoved = OrderByPoolSize(PrepareAll(input.GenreLoved, cancellationToken), cancellationToken);
        var director = OrderPeopleStream(input.Director, stats.DirectorLiked, stats.DirectorLibrary, cancellationToken);
        var actor = OrderPeopleStream(input.Actor, stats.ActorLiked, stats.ActorLibrary, cancellationToken);
        var decadeLoved = OrderDecadeLoved(PrepareAll(input.DecadeLoved, cancellationToken), cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        return new RecommendationOrderedRowStreams(
            [.. orderedBecause.Where(HasUnwatchedHit)],
            [.. orderedBecause.Where(row => !HasUnwatchedHit(row))],
            genreToWatch,
            genreLoved,
            director,
            actor,
            decadeLoved);
    }

    public static IReadOnlyList<RecommendationComposedRow> Compose(
        RecommendationRowFeedInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        var streams = OrderAndRoute(input, cancellationToken);
        var pickStream = BuildPickStream(
            streams,
            PrepareOptional(input.Recent, cancellationToken),
            PrepareOptional(input.Short, cancellationToken),
            PrepareOptional(input.HighlyRated, cancellationToken),
            cancellationToken);
        var rewatchStream = BuildRewatchStream(
            streams,
            PrepareOptional(input.RomcomsLoved, cancellationToken),
            PrepareOptional(input.HighestRated, cancellationToken),
            cancellationToken);

        var seen = new HashSet<int>();
        var result = new List<RecommendationComposedRow>();
        if (PrepareOptional(input.Series, cancellationToken) is { } series)
        {
            Place(series, seen, result, cancellationToken);
        }

        var placedPicks = 0;
        var rewatchIndex = 0;
        foreach (var pick in pickStream)
        {
            if (!Place(pick, seen, result, cancellationToken))
            {
                continue;
            }

            placedPicks++;
            if (placedPicks % 2 == 0)
            {
                rewatchIndex = PlaceNextRewatch(rewatchStream, rewatchIndex, seen, result, cancellationToken);
            }
        }

        while (rewatchIndex < rewatchStream.Count)
        {
            rewatchIndex = PlaceNextRewatch(rewatchStream, rewatchIndex, seen, result, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }

    private static IReadOnlyList<RecommendationCandidateRow> OrderGenreToWatch(
        RecommendationRowFeedInput input,
        OrderingStats stats,
        CancellationToken cancellationToken) =>
        OrderByLikedCount(
            PrepareAll(input.GenreToWatch, cancellationToken),
            row => stats.LikedByGenre.GetValueOrDefault(row.Subject?.Id ?? 0),
            cancellationToken);

    private static IReadOnlyList<RecommendationCandidateRow> OrderPeopleStream(
        IReadOnlyList<RecommendationCandidateRow> rows,
        Dictionary<int, int> likedBy,
        Dictionary<int, int> libraryBy,
        CancellationToken cancellationToken) =>
        OrderPeople(
            PrepareAll(rows, cancellationToken),
            row => likedBy.GetValueOrDefault(row.Subject?.Id ?? 0),
            row => libraryBy.GetValueOrDefault(row.Subject?.Id ?? 0),
            cancellationToken);

    private static IReadOnlyList<RecommendationCandidateRow> OrderBecauseYouLiked(
        List<RecommendationCandidateRow> rows,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ordered = rows
            .OrderByDescending(row => row.Items.Count(item => !item.Movie.IsWatched))
            .ThenByDescending(row => row.Items.Max(item => item.Score ?? double.NegativeInfinity))
            .ThenByDescending(row => row.Items.Count)
            .ThenBy(row => row.Subject?.Name ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.Subject?.Id ?? 0)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        return ordered;
    }

    private static IReadOnlyList<RecommendationCandidateRow> OrderByLikedCount(
        List<RecommendationCandidateRow> rows,
        Func<RecommendationCandidateRow, int> likedBy,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ordered = rows
            .OrderByDescending(likedBy)
            .ThenBy(row => row.Subject?.Id ?? 0)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        return ordered;
    }

    private static IReadOnlyList<RecommendationCandidateRow> OrderByPoolSize(
        List<RecommendationCandidateRow> rows,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ordered = rows
            .OrderByDescending(row => row.Items.Count)
            .ThenBy(row => row.Subject?.Id ?? 0)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        return ordered;
    }

    private static IReadOnlyList<RecommendationCandidateRow> OrderPeople(
        List<RecommendationCandidateRow> rows,
        Func<RecommendationCandidateRow, int> likedBy,
        Func<RecommendationCandidateRow, int> libraryBy,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ordered = rows
            .OrderByDescending(likedBy)
            .ThenByDescending(libraryBy)
            .ThenBy(row => row.Subject?.Name ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.Subject?.Id ?? 0)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        return ordered;
    }

    private static IReadOnlyList<RecommendationCandidateRow> OrderDecadeLoved(
        List<RecommendationCandidateRow> rows,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ordered = rows
            .OrderByDescending(row => row.Items.Count(item => item.Movie.Review.IsLiked))
            .ThenBy(row => row.Subject?.Id ?? 0)
            .ToList();

        cancellationToken.ThrowIfCancellationRequested();

        return ordered;
    }

    private static bool HasUnwatchedHit(RecommendationCandidateRow row) =>
        row.Items.Any(item => !item.Movie.IsWatched);

    private static List<RecommendationCandidateRow> BuildPickStream(
        RecommendationOrderedRowStreams streams,
        RecommendationCandidateRow? recent,
        RecommendationCandidateRow? shortRow,
        RecommendationCandidateRow? highlyRated,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var stream = new List<RecommendationCandidateRow>();
        AddAt(stream, streams.BecausePicks, 0);
        AddIfPresent(stream, recent);
        AddAt(stream, streams.BecausePicks, 1);
        AddAt(stream, streams.GenreToWatch, 0);
        AddAt(stream, streams.BecausePicks, 2);
        AddIfPresent(stream, shortRow);
        AddAt(stream, streams.BecausePicks, 3);
        AddAt(stream, streams.GenreToWatch, 1);
        AddIfPresent(stream, highlyRated);
        stream.AddRange(RoundRobin(
        [
            [.. streams.BecausePicks.Skip(4)],
            [.. streams.GenreToWatch.Skip(2)],
        ]));

        cancellationToken.ThrowIfCancellationRequested();

        return stream;
    }

    private static List<RecommendationCandidateRow> BuildRewatchStream(
        RecommendationOrderedRowStreams streams,
        RecommendationCandidateRow? romcomsLoved,
        RecommendationCandidateRow? highestRated,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var stream = new List<RecommendationCandidateRow>();
        AddIfPresent(stream, romcomsLoved);
        AddAt(stream, streams.Director, 0);
        AddAt(stream, streams.GenreLoved, 0);
        AddAt(stream, streams.Actor, 0);
        AddAt(stream, streams.BecauseRewatch, 0);
        AddAt(stream, streams.Director, 1);
        AddAt(stream, streams.GenreLoved, 1);
        AddAt(stream, streams.Actor, 1);
        AddIfPresent(stream, highestRated);
        AddAt(stream, streams.BecauseRewatch, 1);
        stream.AddRange(RoundRobin(
        [
            [.. streams.GenreLoved.Skip(2)],
            [.. streams.Director.Skip(2)],
            [.. streams.Actor.Skip(2)],
            [.. streams.BecauseRewatch.Skip(2)],
            [.. streams.DecadeLoved],
        ]));

        cancellationToken.ThrowIfCancellationRequested();

        return stream;
    }

    private static List<RecommendationCandidateRow> RoundRobin(
        IReadOnlyList<IReadOnlyList<RecommendationCandidateRow>> streams)
    {
        var result = new List<RecommendationCandidateRow>();
        var longest = streams.Count == 0 ? 0 : streams.Max(stream => stream.Count);
        for (var index = 0; index < longest; index++)
        {
            foreach (var stream in streams)
            {
                if (index < stream.Count)
                {
                    result.Add(stream[index]);
                }
            }
        }

        return result;
    }

    private static void AddAt(
        List<RecommendationCandidateRow> stream,
        IReadOnlyList<RecommendationCandidateRow> rows,
        int index)
    {
        if (index < rows.Count)
        {
            stream.Add(rows[index]);
        }
    }

    private static void AddIfPresent(
        List<RecommendationCandidateRow> stream,
        RecommendationCandidateRow? row)
    {
        if (row is not null)
        {
            stream.Add(row);
        }
    }

    private static int PlaceNextRewatch(
        IReadOnlyList<RecommendationCandidateRow> stream,
        int start,
        HashSet<int> seen,
        List<RecommendationComposedRow> result,
        CancellationToken cancellationToken)
    {
        var index = start;
        while (index < stream.Count)
        {
            var candidate = stream[index];
            index++;
            if (Place(candidate, seen, result, cancellationToken))
            {
                return index;
            }
        }

        return index;
    }

    private static bool Place(
        RecommendationCandidateRow candidate,
        HashSet<int> seen,
        List<RecommendationComposedRow> result,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fresh = candidate.Items.Where(item => !seen.Contains(item.Movie.Id.Value)).ToList();
        if (fresh.Count < MinimumNewFilms)
        {
            return false;
        }

        var repeated = candidate.Items.Where(item => seen.Contains(item.Movie.Id.Value)).ToList();
        var emitted = fresh
            .Concat(repeated)
            .Take(MaximumCardsPerRow)
            .Select(item => candidate.Kind.Equals(RecommendationRowKind.BecauseYouLiked)
                ? item
                : item with { Evidence = null })
            .ToList();

        result.Add(new RecommendationComposedRow(
            candidate.Kind,
            candidate.Key,
            candidate.Subject,
            candidate.SeeAll,
            DeriveRewatch(candidate.Kind, emitted),
            emitted));
        foreach (var item in emitted)
        {
            seen.Add(item.Movie.Id.Value);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return true;
    }

    private static bool DeriveRewatch(
        RecommendationRowKind kind,
        IReadOnlyList<RecommendationRowItem> emitted)
    {
        if (kind.Equals(RecommendationRowKind.BecauseYouLiked))
        {
            return emitted.All(item => item.Movie.IsWatched);
        }

        if (kind.Equals(RecommendationRowKind.Director) || kind.Equals(RecommendationRowKind.Actor))
        {
            var watched = emitted.Count(item => item.Movie.IsWatched);
            return watched * 2 > emitted.Count;
        }

        return IsAlwaysRewatchKind(kind);
    }

    private static bool IsAlwaysRewatchKind(RecommendationRowKind kind) =>
        kind.Equals(RecommendationRowKind.RomcomsLoved)
        || kind.Equals(RecommendationRowKind.GenreLoved)
        || kind.Equals(RecommendationRowKind.HighestRated)
        || kind.Equals(RecommendationRowKind.DecadeLoved);

    private static List<RecommendationCandidateRow> PrepareAll(
        IReadOnlyList<RecommendationCandidateRow> rows,
        CancellationToken cancellationToken)
    {
        var prepared = new List<RecommendationCandidateRow>(rows.Count);
        foreach (var row in rows)
        {
            if (Prepare(row, cancellationToken) is { } candidate)
            {
                prepared.Add(candidate);
            }
        }

        return prepared;
    }

    private static RecommendationCandidateRow? PrepareOptional(
        RecommendationCandidateRow? row,
        CancellationToken cancellationToken) =>
        row is null ? null : Prepare(row, cancellationToken);

    private static RecommendationCandidateRow? Prepare(
        RecommendationCandidateRow row,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var seen = new HashSet<int>();
        var items = new List<RecommendationRowItem>(row.Items.Count);
        foreach (var item in row.Items)
        {
            if (!item.Movie.Review.IsDisliked && seen.Add(item.Movie.Id.Value))
            {
                items.Add(item);
            }
        }

        return items.Count == 0 ? null : row with { Items = items };
    }

    private sealed record OrderingStats(
        Dictionary<int, int> LikedByGenre,
        Dictionary<int, int> DirectorLiked,
        Dictionary<int, int> DirectorLibrary,
        Dictionary<int, int> ActorLiked,
        Dictionary<int, int> ActorLibrary);

    private static OrderingStats BuildStats(
        RecommendationRowFeedInput input,
        CancellationToken cancellationToken)
    {
        var entriesById = new Dictionary<int, RecommendationLibraryEntry>();
        foreach (var entry in input.Entries)
        {
            entriesById.TryAdd(entry.Id.Value, entry);
        }

        var stats = new OrderingStats(
            new Dictionary<int, int>(),
            new Dictionary<int, int>(),
            new Dictionary<int, int>(),
            new Dictionary<int, int>(),
            new Dictionary<int, int>());
        foreach (var identities in input.Identities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!entriesById.TryGetValue(identities.MovieId.Value, out var entry))
            {
                continue;
            }

            if (entry.Review.IsLiked)
            {
                AddLikedCounts(identities.Genres, stats.LikedByGenre);
            }

            AddPersonCounts(identities.Directors, entry.Review.IsLiked, stats.DirectorLiked, stats.DirectorLibrary);
            AddPersonCounts(identities.Actors, entry.Review.IsLiked, stats.ActorLiked, stats.ActorLibrary);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return stats;
    }

    private static void AddLikedCounts(
        IReadOnlyList<RecommendationEntityIdentity> subjects,
        Dictionary<int, int> likedBy)
    {
        foreach (var id in subjects.Select(subject => subject.Id).Distinct())
        {
            likedBy[id] = likedBy.GetValueOrDefault(id) + 1;
        }
    }

    private static void AddPersonCounts(
        IReadOnlyList<RecommendationEntityIdentity> subjects,
        bool liked,
        Dictionary<int, int> likedBy,
        Dictionary<int, int> libraryBy)
    {
        foreach (var id in subjects.Select(subject => subject.Id).Distinct())
        {
            libraryBy[id] = libraryBy.GetValueOrDefault(id) + 1;
            if (liked)
            {
                likedBy[id] = likedBy.GetValueOrDefault(id) + 1;
            }
        }
    }
}
