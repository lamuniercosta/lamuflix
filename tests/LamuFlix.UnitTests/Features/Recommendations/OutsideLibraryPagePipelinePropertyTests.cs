using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryPagePipelinePropertyTests
{
    private static readonly string[] SeedKeys = ["movie:1", "movie:2", "tmdb:700"];

    private static readonly string[] SeedTitles = ["Seed 1", "Seed 2", "Marked Choice"];

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void Apply_Facets_EqualNaiveRecountWithOppositeFilterOnly(
        int[] tmdbSeeds,
        int seedPick,
        int decadePick)
    {
        // arrange
        var pinned = BuildCards(tmdbSeeds);
        string? seed = PickSeed(seedPick);
        int? decade = PickDecade(decadePick);

        string[]? seedList = seed is null ? null : [seed];
        int[]? decadeList = decade is null ? null : [decade.Value];

        // act
        var result = OutsideLibraryPagePipeline.Apply(
            pinned, 1, 100, OutsideLibrarySort.Match, seedList, decadeList);

        // assert
        result.Facets.Seeds.ShouldBe(ExpectedSeedFacets(pinned, decade));
        result.Facets.Decades.ShouldBe(ExpectedDecadeFacets(pinned, seed));
        result.Items.ShouldBe(ExpectedFiltered(pinned, seed, decade));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void Recommendation_EqualCards_HaveEqualHashCodesAndCopySeedsAtConstruction(
        int tmdbPick,
        int[] seedPicks)
    {
        // arrange
        var seeds = BuildSeeds(seedPicks);
        var tmdbId = (int)(Math.Abs((long)tmdbPick) % 1000) + 100;
        var card = new OutsideLibraryRecommendation(
            tmdbId, "Title", 1999, "/poster.jpg", "Recommended", seeds);
        var twinSource = BuildSeeds(seedPicks);
        var twin = new OutsideLibraryRecommendation(
            tmdbId, "Title", 1999, "/poster.jpg", "Recommended", twinSource);

        // act
        seeds.Add(new OutsideLibrarySeed("movie:999", "Later Mutation"));

        // assert
        card.ShouldBe(twin);
        card.GetHashCode().ShouldBe(twin.GetHashCode());
        card.Seeds.Count.ShouldBe(twinSource.Count);
        card.Seeds.ShouldNotContain(seed => seed.Key == "movie:999");
    }

    private static OutsideLibraryRecommendation[] BuildCards(int[] tmdbSeeds)
    {
        var ids = tmdbSeeds
            .Select(value => (int)(Math.Abs((long)value) % 40) + 100)
            .Distinct()
            .Take(12)
            .ToArray();
        return [.. ids.Select((id, index) => new OutsideLibraryRecommendation(
            id,
            $"Title {id % 5}",
            id % 7 == 0 ? null : 1975 + (id % 40),
            null,
            "Recommended",
            SeedsFor(index)))];
    }

    private static List<OutsideLibrarySeed> BuildSeeds(int[] seedPicks)
    {
        var indexes = seedPicks
            .Select(value => (int)(Math.Abs((long)value) % 3))
            .Distinct()
            .OrderBy(index => index)
            .ToArray();
        return [.. indexes.Select(index => new OutsideLibrarySeed(SeedKeys[index], SeedTitles[index]))];
    }

    private static OutsideLibrarySeed[] SeedsFor(int index)
    {
        var seeds = new List<OutsideLibrarySeed>();
        if (index % 2 == 0)
        {
            seeds.Add(new OutsideLibrarySeed(SeedKeys[0], SeedTitles[0]));
        }

        if (index % 3 == 0)
        {
            seeds.Add(new OutsideLibrarySeed(SeedKeys[1], SeedTitles[1]));
        }

        if (index % 5 == 0)
        {
            seeds.Add(new OutsideLibrarySeed(SeedKeys[2], SeedTitles[2]));
        }

        return [.. seeds];
    }

    private static string? PickSeed(int seedPick) =>
        (int)(Math.Abs((long)seedPick) % 4) switch
        {
            0 => null,
            1 => SeedKeys[0],
            2 => SeedKeys[1],
            _ => SeedKeys[2],
        };

    private static int? PickDecade(int decadePick) =>
        (int)(Math.Abs((long)decadePick) % 4) switch
        {
            0 => null,
            1 => 1980,
            2 => 1990,
            _ => 2000,
        };

    private static bool MatchesDecade(OutsideLibraryRecommendation card, int? decade) =>
        decade is null || DecadeOf(card) == decade;

    private static bool MatchesSeed(OutsideLibraryRecommendation card, string? seed) =>
        seed is null || card.Seeds.Any(cardSeed => string.Equals(cardSeed.Key, seed, StringComparison.Ordinal));

    private static int? DecadeOf(OutsideLibraryRecommendation card) =>
        card.ReleaseYear is { } year ? (year / 10) * 10 : null;

    private static OutsideLibrarySeedFacet[] ExpectedSeedFacets(
        IReadOnlyList<OutsideLibraryRecommendation> pinned,
        int? decade) =>
        [.. pinned
            .Where(card => MatchesDecade(card, decade))
            .SelectMany(card => card.Seeds.Select(cardSeed => cardSeed.Key).Distinct())
            .GroupBy(key => key, StringComparer.Ordinal)
            .Select(group => new OutsideLibrarySeedFacet(
                group.Key,
                SeedTitles[Array.IndexOf(SeedKeys, group.Key)],
                group.Count()))
            .OrderByDescending(facet => facet.Count)
            .ThenBy(facet => facet.Key, StringComparer.Ordinal)];

    private static OutsideLibraryDecadeFacet[] ExpectedDecadeFacets(
        IReadOnlyList<OutsideLibraryRecommendation> pinned,
        string? seed) =>
        [.. pinned
            .Where(card => MatchesSeed(card, seed))
            .Select(DecadeOf)
            .Where(decade => decade is not null)
            .Select(decade => decade.GetValueOrDefault())
            .GroupBy(decade => decade)
            .Select(group => new OutsideLibraryDecadeFacet(group.Key, group.Count()))
            .OrderBy(facet => facet.Decade)];

    private static OutsideLibraryRecommendation[] ExpectedFiltered(
        IReadOnlyList<OutsideLibraryRecommendation> pinned,
        string? seed,
        int? decade) =>
        [.. pinned.Where(card => MatchesSeed(card, seed) && MatchesDecade(card, decade))];
}
