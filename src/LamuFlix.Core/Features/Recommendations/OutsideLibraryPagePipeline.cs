using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record OutsideLibrarySeedFacet(string Key, string Title, int Count);

public sealed record OutsideLibraryDecadeFacet(int Decade, int Count);

public sealed record OutsideLibraryPageFacets(
    IReadOnlyList<OutsideLibrarySeedFacet> Seeds,
    IReadOnlyList<OutsideLibraryDecadeFacet> Decades);

public sealed record OutsideLibraryPageResult(
    IReadOnlyList<OutsideLibraryRecommendation> Items,
    int Page,
    int PageSize,
    int TotalCount,
    OutsideLibraryPageFacets Facets);

public static class OutsideLibraryPagePipeline
{
    public static OutsideLibraryPageResult Apply(
        IReadOnlyList<OutsideLibraryRecommendation> pinnedList,
        int page,
        int pageSize,
        OutsideLibrarySort sort,
        IReadOnlyList<string>? seeds,
        IReadOnlyList<int>? decades)
    {
        ArgumentNullException.ThrowIfNull(pinnedList);
        ArgumentNullException.ThrowIfNull(sort);
        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "The page must be positive.");
        }

        if (pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                pageSize,
                "The page size must be between 1 and 100.");
        }

        var seedSet = seeds is { Count: > 0 }
            ? new HashSet<string>(seeds, StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var decadeSet = decades is { Count: > 0 }
            ? new HashSet<int>(decades)
            : new HashSet<int>();
        var filtered = new List<(int MatchRank, OutsideLibraryRecommendation Card)>();
        var seedCounts = new Dictionary<string, (string Title, int Count)>(StringComparer.Ordinal);
        var decadeCounts = new Dictionary<int, int>();
        for (var matchRank = 0; matchRank < pinnedList.Count; matchRank++)
        {
            Collect(pinnedList[matchRank], matchRank, seedSet, decadeSet, filtered, seedCounts, decadeCounts);
        }

        var sorted = SortFiltered(filtered, sort);
        return new OutsideLibraryPageResult(
            SlicePage(sorted, page, pageSize),
            page,
            pageSize,
            filtered.Count,
            new OutsideLibraryPageFacets(ToSeedFacets(seedCounts), ToDecadeFacets(decadeCounts)));
    }

    private static void Collect(
        OutsideLibraryRecommendation card,
        int matchRank,
        HashSet<string> seeds,
        HashSet<int> decades,
        List<(int MatchRank, OutsideLibraryRecommendation Card)> filtered,
        Dictionary<string, (string Title, int Count)> seedCounts,
        Dictionary<int, int> decadeCounts)
    {
        var matchesSeed = MatchesSeed(card, seeds);
        var cardDecade = DecadeOf(card);
        var matchesDecade = MatchesDecade(cardDecade, decades);
        if (matchesDecade)
        {
            AddSeedCounts(card, seedCounts);
        }

        AddDecadeCount(matchesSeed, cardDecade, decadeCounts);
        if (matchesSeed && matchesDecade)
        {
            filtered.Add((matchRank, card));
        }
    }

    private static bool MatchesSeed(OutsideLibraryRecommendation card, HashSet<string> seeds) =>
        seeds.Count == 0 || HasSeed(card, seeds);

    private static bool MatchesDecade(int? cardDecade, HashSet<int> decades) =>
        decades.Count == 0 || (cardDecade is { } decade && decades.Contains(decade));

    private static void AddDecadeCount(
        bool matchesSeed,
        int? cardDecade,
        Dictionary<int, int> decadeCounts)
    {
        if (matchesSeed && cardDecade is { } decade)
        {
            decadeCounts[decade] = decadeCounts.GetValueOrDefault(decade) + 1;
        }
    }

    private static bool HasSeed(OutsideLibraryRecommendation card, HashSet<string> seeds) =>
        card.Seeds.Any(cardSeed => seeds.Contains(cardSeed.Key));

    private static int? DecadeOf(OutsideLibraryRecommendation card) =>
        card.ReleaseYear is { } year ? (year / 10) * 10 : null;

    private static void AddSeedCounts(
        OutsideLibraryRecommendation card,
        Dictionary<string, (string Title, int Count)> seedCounts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cardSeed in card.Seeds)
        {
            if (!seen.Add(cardSeed.Key))
            {
                continue;
            }

            var current = seedCounts.GetValueOrDefault(cardSeed.Key);
            seedCounts[cardSeed.Key] = (
                current == default ? cardSeed.Title : current.Title,
                current.Count + 1);
        }
    }

    private static IReadOnlyList<OutsideLibrarySeedFacet> ToSeedFacets(
        Dictionary<string, (string Title, int Count)> seedCounts) =>
        [.. seedCounts
            .Select(pair => new OutsideLibrarySeedFacet(pair.Key, pair.Value.Title, pair.Value.Count))
            .OrderByDescending(facet => facet.Count)
            .ThenBy(facet => facet.Key, StringComparer.Ordinal)];

    private static IReadOnlyList<OutsideLibraryDecadeFacet> ToDecadeFacets(
        Dictionary<int, int> decadeCounts) =>
        [.. decadeCounts
            .Select(pair => new OutsideLibraryDecadeFacet(pair.Key, pair.Value))
            .OrderBy(facet => facet.Decade)];

    private static List<OutsideLibraryRecommendation> SortFiltered(
        List<(int MatchRank, OutsideLibraryRecommendation Card)> filtered,
        OutsideLibrarySort sort)
    {
        IEnumerable<(int MatchRank, OutsideLibraryRecommendation Card)> sorted;
        if (ReferenceEquals(sort, OutsideLibrarySort.Title))
        {
            sorted = filtered
                .OrderBy(item => item.Card.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.MatchRank)
                .ThenBy(item => item.Card.TmdbId);
        }
        else if (ReferenceEquals(sort, OutsideLibrarySort.Year))
        {
            sorted = filtered
                .OrderBy(item => item.Card.ReleaseYear is null)
                .ThenByDescending(item => item.Card.ReleaseYear)
                .ThenBy(item => item.MatchRank)
                .ThenBy(item => item.Card.TmdbId);
        }
        else
        {
            sorted = filtered
                .OrderBy(item => item.MatchRank)
                .ThenBy(item => item.Card.TmdbId);
        }

        return [.. sorted.Select(item => item.Card)];
    }

    private static IReadOnlyList<OutsideLibraryRecommendation> SlicePage(
        IReadOnlyList<OutsideLibraryRecommendation> sorted,
        int page,
        int pageSize)
    {
        var offset = ((long)page - 1) * pageSize;
        if (offset >= sorted.Count)
        {
            return [];
        }

        return [.. sorted.Skip((int)offset).Take(pageSize)];
    }
}
