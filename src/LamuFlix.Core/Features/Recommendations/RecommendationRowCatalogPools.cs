using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

internal static class RecommendationRowPoolOrdering
{
    public static decimal? RatingOf(RecommendationLibraryEntry entry) =>
        entry.Summary.ImdbRating ?? entry.Features.ImdbRating?.Value;

    public static IReadOnlyList<RecommendationRowItem> Itemize(IEnumerable<RecommendationLibraryEntry> entries) =>
        [.. entries.Select(entry => new RecommendationRowItem(entry.Summary, null, null))];

    public static IEnumerable<RecommendationLibraryEntry> ByRating(IEnumerable<RecommendationLibraryEntry> entries) =>
        entries
            .OrderBy(entry => RatingOf(entry) is null)
            .ThenByDescending(entry => RatingOf(entry))
            .ThenBy(entry => entry.Summary.Title, StringComparer.Ordinal)
            .ThenBy(entry => entry.Id.Value);
}

public static class RecommendationRowCatalogPools
{
    private const int ShortMaximumMinutes = 100;
    private const decimal HighlyRatedMinimumRating = 7.5m;
    private const string RomanceGenreName = "Romance";
    private const string ComedyGenreName = "Comedy";
    private const int RecentPageSize = 500;

    public static RecommendationCandidateRow? Series(IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var watchedCollections = new HashSet<int>(
            entries
                .Where(entry => entry.IsWatched)
                .Select(entry => entry.Features.CollectionId)
                .OfType<int>());

        var pool = entries
            .Where(entry => IsUnwatched(entry)
                && entry.Features.CollectionId is { } collectionId
                && watchedCollections.Contains(collectionId))
            .OrderBy(entry => entry.Features.CollectionName ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(entry => entry.Features.CollectionId)
            .ThenBy(entry => entry.Features.ReleaseYear is null)
            .ThenBy(entry => entry.Features.ReleaseYear)
            .ThenBy(entry => entry.Id.Value)
            .ToList();

        return Row(RecommendationRowKind.Series, pool);
    }

    public static async Task<RecommendationCandidateRow?> RecentAsync(IMovieCatalog catalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var films = new List<MovieSummary>();
        var fetched = 0;
        int totalCount;
        var pageNumber = 1;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var page = await catalog.BrowseAsync(
                new MovieQuery
                {
                    Sort = MovieSort.Added,
                    Direction = SortDirection.Descending,
                    Page = new Page(pageNumber, RecentPageSize),
                },
                cancellationToken);
            totalCount = page.TotalCount;
            fetched += page.Items.Length;
            films.AddRange(page.Items.Where(film => !film.Review.IsDisliked));

            if (fetched >= totalCount || page.Items.Length == 0)
            {
                break;
            }

            pageNumber++;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (films.Count == 0)
        {
            return null;
        }

        var seeAll = new RecommendationSeeAllTarget(
            null,
            null,
            null,
            MovieSort.Added,
            SortDirection.Descending,
            totalCount);
        IReadOnlyList<RecommendationRowItem> items =
            [.. films.Select(film => new RecommendationRowItem(film, null, null))];

        return new RecommendationCandidateRow(RecommendationRowKind.Recent, null, seeAll, items);
    }

    public static RecommendationCandidateRow? Short(IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(entry => IsUnwatched(entry) && RuntimeMinutes(entry) is <= ShortMaximumMinutes));

        return Row(RecommendationRowKind.Short, pool);
    }

    public static RecommendationCandidateRow? HighlyRated(IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(entry => IsUnwatched(entry)
                && RecommendationRowPoolOrdering.RatingOf(entry) is >= HighlyRatedMinimumRating));

        return Row(RecommendationRowKind.HighlyRated, pool);
    }

    public static RecommendationCandidateRow? RomcomsLoved(IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(entry => entry.IsWatched
                && entry.Review.IsLiked
                && entry.Features.Genres.Contains(RomanceGenreName)
                && entry.Features.Genres.Contains(ComedyGenreName)));

        return Row(RecommendationRowKind.RomcomsLoved, pool);
    }

    public static RecommendationCandidateRow? HighestRated(IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(entry => entry.Review.IsLiked && !entry.Review.IsDisliked));

        return Row(RecommendationRowKind.HighestRated, pool);
    }

    internal static bool IsUnwatched(RecommendationLibraryEntry entry) =>
        !entry.IsWatched && !entry.Review.IsDisliked;

    private static int? RuntimeMinutes(RecommendationLibraryEntry entry) =>
        entry.Features.Runtime?.Minutes ?? entry.Summary.Runtime;

    private static RecommendationCandidateRow? Row(
        RecommendationRowKind kind,
        IEnumerable<RecommendationLibraryEntry> pool)
    {
        var ordered = pool.ToList();
        return ordered.Count == 0
            ? null
            : new RecommendationCandidateRow(kind, null, null, RecommendationRowPoolOrdering.Itemize(ordered));
    }
}
