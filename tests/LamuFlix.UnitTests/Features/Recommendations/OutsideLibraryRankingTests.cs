using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryRankingTests
{
    [Fact]
    public void RankAll_NullSnapshot_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryRanking.RankAll(null!, Options()));

        // assert
        failure.ParamName.ShouldBe("snapshot");
    }

    [Fact]
    public void RankAll_NullOptions_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryRanking.RankAll(new OutsideLibraryRecommendationSnapshot([], []), null!));

        // assert
        failure.ParamName.ShouldBe("options");
    }

    [Fact]
    public void RankAll_ZeroWeightCandidate_IsExcluded()
    {
        // arrange
        var contributions = Pair(1, 201, Review.Liked, false, false, "Candidate 201")
            .Concat(Pair(3, 202, Review.None, false, false, "Candidate 202"))
            .ToArray();

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([201]);
    }

    [Fact]
    public void RankAll_BlankTitleCandidate_IsExcluded()
    {
        // arrange
        var contributions = Pair(1, 201, Review.Liked, false, false, "Candidate 201")
            .Concat(Pair(3, 202, Review.Liked, false, false, "   "))
            .ToArray();

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([201]);
    }

    [Fact]
    public void RankAll_DuplicateContribution_CountsEachSeedOnce()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 201, Review.Liked, false, false, "Candidate 201"),
            Contribution(1, 201, Review.Liked, false, false, "Candidate 201"),
            Contribution(2, 201, Review.Liked, false, false, "Candidate 201"),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.ShouldHaveSingleItem().Score.ShouldBe(4L);
    }

    [Fact]
    public void RankAll_DislikedOrUnactionableWatchlistCandidates_AreSuppressed()
    {
        // arrange
        var contributions = Pair(1, 201, Review.Liked, false, false, "Candidate 201")
            .Concat(Pair(3, 202, Review.Disliked, true, false, "Candidate 202"))
            .Concat(Pair(5, 203, Review.None, true, true, "Candidate 203"))
            .Concat(Pair(7, 204, Review.Liked, false, true, "Candidate 204"))
            .ToArray();

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).OrderBy(id => id).ShouldBe([201, 203, 204]);
        ranked.Single(candidate => candidate.TmdbId == 201).Score.ShouldBe(4L);
        ranked.Single(candidate => candidate.TmdbId == 204).Score.ShouldBe(4L);
        ranked.Single(candidate => candidate.TmdbId == 203).Score.ShouldBe(2L);
    }

    [Fact]
    public void RankAll_IrregularSpacing_MatchesLibraryTitle()
    {
        // arrange
        OutsideLibraryMovieIdentity[] library =
        [
            new(null, "Candidate 201", 2001),
            new(null, "Candidate 202", 2001),
        ];
        var contributions = Pair(1, 201, Review.Liked, false, false, " Candidate 201")
            .Concat(Pair(3, 202, Review.Liked, false, false, "Candidate  202"))
            .ToArray();

        // act
        var ranked = OutsideLibraryRanking.RankAll(new OutsideLibraryRecommendationSnapshot(contributions, library), Options());

        // assert
        ranked.ShouldBeEmpty();
    }

    [Fact]
    public void RankAll_MarkedLikedAndWatched_UseCurrentChoiceWeightsAndReasonTitles()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Marked(700, 201, OutsideLibraryChoice.Liked, "Marked One"),
            Marked(701, 202, OutsideLibraryChoice.Watched, "Marked Two"),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([201, 202]);
        ranked.Select(candidate => candidate.Score).ShouldBe([2L, 1L]);
        ranked.Select(candidate => candidate.Card.Reason).ShouldBe(
        [
            "Recommended for Marked One",
            "Recommended for Marked Two",
        ]);
    }

    [Fact]
    public void RankAll_MixedSources_DistinctSeedsSatisfyTwoSeedAgreement()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 900, Review.Liked, false, false, "Candidate 900"),
            Marked(700, 900, OutsideLibraryChoice.Watched, "Marked Title"),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        var candidate = ranked.ShouldHaveSingleItem();
        candidate.SeedCount.ShouldBe(2);
        candidate.Score.ShouldBe(3L);
        candidate.Card.Reason.ShouldBe("Recommended for Seed 1 and Marked Title");
    }

    [Fact]
    public void RankAll_SourceIdCollision_LibraryAndMarkedSeedsRemainDistinct()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(700, 900, Review.Liked, false, false, "Candidate 900"),
            Marked(700, 900, OutsideLibraryChoice.Liked, "Marked Title"),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        var candidate = ranked.ShouldHaveSingleItem();
        candidate.SeedCount.ShouldBe(2);
        candidate.Score.ShouldBe(4L);
        candidate.Card.Reason.ShouldBe("Recommended for Seed 700 and Marked Title");
    }

    [Fact]
    public void RankAll_NotInterestedMarkedSeed_IsExcludedDespiteStoredRows()
    {
        // arrange
        var contributions = Pair(1, 201, Review.Liked, false, false, "Candidate 201")
            .Concat([Marked(700, 202, OutsideLibraryChoice.NotInterested, "Marked Title")])
            .ToArray();

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([201]);
        ranked.ShouldHaveSingleItem().SeedCount.ShouldBe(2);
    }

    [Fact]
    public void RankAll_MarkedSeedMatchingLibraryMovie_IsDropped()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
        [
            Marked(500, 900, OutsideLibraryChoice.Liked, "Marked Library Copy"),
            .. Pair(1, 901, Review.Liked, false, false, "Candidate 901"),
        ],
            [new OutsideLibraryMovieIdentity(500, "Library Copy", 2001)]);

        // act
        var ranked = OutsideLibraryRanking.RankAll(snapshot, Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([901]);
    }

    [Fact]
    public void RankAll_MixedContributions_KeepLibraryExclusionAndChosenCandidateExclusion()
    {
        // arrange
        var contributions = Pair(1, 900, Review.Liked, false, false, "Candidate 900")
            .Concat([Marked(700, 900, OutsideLibraryChoice.Liked, "Marked Title")])
            .Concat(Pair(3, 901, Review.Liked, false, false, "Library Candidate"))
            .Concat([Marked(701, 902, OutsideLibraryChoice.Liked, "Chosen Marked")])
            .ToArray();
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            contributions,
            [new OutsideLibraryMovieIdentity(901, "Library Candidate", 2001)]);

        // act
        var ranked = OutsideLibraryRanking.RankAll(snapshot.WithoutChosenIds(new HashSet<int> { 902 }), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([900]);
        ranked.ShouldHaveSingleItem().SeedCount.ShouldBe(3);
    }

    [Fact]
    public void RankAll_LibraryAndMarkedSeeds_CarryProvenanceInExistingPreferenceOrder()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 900, Review.Liked, false, false, "Candidate 900"),
            Contribution(2, 900, Review.None, true, false, "Candidate 900"),
            Marked(700, 900, OutsideLibraryChoice.Watched, "Marked Watched"),
            Marked(701, 900, OutsideLibraryChoice.Liked, "Marked Liked"),
        ];

        // act
        var candidate = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options())
            .ShouldHaveSingleItem();

        // assert
        candidate.Card.Seeds.Select(seed => seed.Key)
            .ShouldBe(["movie:1", "tmdb:701", "movie:2", "tmdb:700"]);
        candidate.Card.Seeds.Select(seed => seed.Title)
            .ShouldBe(["Seed 1", "Marked Liked", "Seed 2", "Marked Watched"]);
        candidate.Card.Reason.ShouldBe("Recommended for Seed 1 and Marked Liked");
    }

    [Fact]
    public void RankAll_DuplicateSeedContributions_ProvenanceIsDeduplicated()
    {
        // arrange
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 900, Review.Liked, false, false, "Candidate 900"),
            Contribution(1, 900, Review.Liked, false, false, "Candidate 900"),
            Marked(700, 900, OutsideLibraryChoice.Liked, "Marked Title"),
            Marked(700, 900, OutsideLibraryChoice.Liked, "Marked Title"),
        ];

        // act
        var candidate = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options())
            .ShouldHaveSingleItem();

        // assert
        candidate.SeedCount.ShouldBe(2);
        candidate.Card.Seeds.Select(seed => seed.Key).ShouldBe(["movie:1", "tmdb:700"]);
    }

    [Fact]
    public void Apply_CrossFilteredFacets_CoverThePinnedListUnderTheOtherFilterOnly()
    {
        // arrange
        OutsideLibraryRecommendation[] pinned =
        [
            Card(100, "Film 100", 1994, "movie:1", "tmdb:700"),
            Card(101, "Film 101", 1987, "movie:1", "movie:2"),
            Card(102, "Film 102", null, "movie:2", "movie:2"),
        ];

        // act
        var result = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, ["movie:1"], [1990]);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([100]);
        result.TotalCount.ShouldBe(1);
        result.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "movie:1", 1),
            new OutsideLibrarySeedFacet("tmdb:700", "tmdb:700", 1),
        ]);
        result.Facets.Decades.ShouldBe(
        [
            new OutsideLibraryDecadeFacet(1980, 1),
            new OutsideLibraryDecadeFacet(1990, 1),
        ]);
    }

    [Fact]
    public void Apply_NoFilters_SeedCountsAreDeduplicatedPerCardAndOrderedByCountThenKey()
    {
        // arrange
        OutsideLibraryRecommendation[] pinned =
        [
            Card(100, "Film 100", 1994, "movie:1", "tmdb:700"),
            Card(101, "Film 101", 1987, "movie:1", "movie:2"),
            Card(102, "Film 102", null, "movie:2", "movie:2"),
        ];

        // act
        var result = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, null, null);

        // assert
        result.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "movie:1", 2),
            new OutsideLibrarySeedFacet("movie:2", "movie:2", 2),
            new OutsideLibrarySeedFacet("tmdb:700", "tmdb:700", 1),
        ]);
        result.Facets.Decades.ShouldBe(
        [
            new OutsideLibraryDecadeFacet(1980, 1),
            new OutsideLibraryDecadeFacet(1990, 1),
        ]);
    }

    [Fact]
    public void Apply_SortMatch_PreservesThePinnedMatchRankOrder()
    {
        // act
        var result = OutsideLibraryPagePipeline.Apply(PinnedForSort(), 1, 20, OutsideLibrarySort.Match, null, null);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([400, 100, 200, 300]);
        result.TotalCount.ShouldBe(4);
    }

    [Fact]
    public void Apply_SortTitle_UsesOrdinalIgnoreCaseThenMatchRank()
    {
        // act
        var result = OutsideLibraryPagePipeline.Apply(PinnedForSort(), 1, 20, OutsideLibrarySort.Title, null, null);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([100, 200, 400, 300]);
    }

    [Fact]
    public void Apply_SortYear_NewestFirstWithUnknownYearsLastThenMatchRankBeforeTmdbId()
    {
        // act
        var result = OutsideLibraryPagePipeline.Apply(PinnedForSort(), 1, 20, OutsideLibrarySort.Year, null, null);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([400, 300, 100, 200]);
    }

    [Fact]
    public void Apply_Paging_SlicesTheSortedListWithoutOverlap()
    {
        // arrange
        var pinned = PinnedForSort();

        // act
        var first = OutsideLibraryPagePipeline.Apply(pinned, 1, 2, OutsideLibrarySort.Match, null, null);
        var second = OutsideLibraryPagePipeline.Apply(pinned, 2, 2, OutsideLibrarySort.Match, null, null);

        // assert
        first.Items.Select(card => card.TmdbId).ShouldBe([400, 100]);
        second.Items.Select(card => card.TmdbId).ShouldBe([200, 300]);
        first.TotalCount.ShouldBe(4);
        second.TotalCount.ShouldBe(4);
    }

    [Fact]
    public void Apply_PastEndAndExtremePages_ReturnNoItemsWithRealTotalAndFacets()
    {
        // arrange
        var pinned = PinnedForSort();

        // act
        var pastEnd = OutsideLibraryPagePipeline.Apply(pinned, 3, 2, OutsideLibrarySort.Match, null, null);
        var extreme = OutsideLibraryPagePipeline.Apply(pinned, int.MaxValue, 100, OutsideLibrarySort.Match, null, null);

        // assert
        pastEnd.Items.ShouldBeEmpty();
        pastEnd.TotalCount.ShouldBe(4);
        pastEnd.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "movie:1", 2),
            new OutsideLibrarySeedFacet("movie:2", "movie:2", 2),
        ]);
        pastEnd.Facets.Decades.ShouldBe(
        [
            new OutsideLibraryDecadeFacet(1990, 1),
            new OutsideLibraryDecadeFacet(2000, 2),
        ]);
        extreme.Items.ShouldBeEmpty();
        extreme.TotalCount.ShouldBe(4);
        extreme.Facets.Seeds.ShouldBe(pastEnd.Facets.Seeds);
        extreme.Facets.Decades.ShouldBe(pastEnd.Facets.Decades);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    public void Apply_NonPositivePage_ThrowsArgumentOutOfRange(int page, int pageSize)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(() =>
            OutsideLibraryPagePipeline.Apply(PinnedForSort(), page, pageSize, OutsideLibrarySort.Match, null, null));

        // assert
        failure.ParamName.ShouldBe("page");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void Apply_PageSizeOutsideOneToHundred_ThrowsArgumentOutOfRange(int pageSize)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(() =>
            OutsideLibraryPagePipeline.Apply(PinnedForSort(), 1, pageSize, OutsideLibrarySort.Match, null, null));

        // assert
        failure.ParamName.ShouldBe("pageSize");
    }

    [Fact]
    public void Apply_NullPinnedList_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryPagePipeline.Apply(null!, 1, 20, OutsideLibrarySort.Match, null, null));

        // assert
        failure.ParamName.ShouldBe("pinnedList");
    }

    [Fact]
    public void Apply_NullSort_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryPagePipeline.Apply(PinnedForSort(), 1, 20, null!, null, null));

        // assert
        failure.ParamName.ShouldBe("sort");
    }

    [Theory]
    [InlineData("match")]
    [InlineData("title")]
    [InlineData("year")]
    public void OutsideLibrarySort_TryFromName_ExactLowercaseTokenSucceeds(string token)
    {
        // act
        var found = OutsideLibrarySort.TryFromName(token, false, out var sort);

        // assert
        found.ShouldBeTrue();
        sort.ShouldNotBeNull();
        sort.Name.ShouldBe(token);
    }

    [Theory]
    [InlineData("Match")]
    [InlineData("TITLE")]
    [InlineData("unknown")]
    public void OutsideLibrarySort_TryFromName_NonExactTokenFails(string token)
    {
        // act
        var found = OutsideLibrarySort.TryFromName(token, false, out _);

        // assert
        found.ShouldBeFalse();
    }

    private static OutsideLibraryRecommendation[] PinnedForSort() =>
    [
        Card(400, "beta", 2001, "movie:1"),
        Card(100, "Alpha", 1999, "movie:1"),
        Card(200, "alpha", null, "movie:2"),
        Card(300, "Gamma", 2001, "movie:2"),
    ];

    private static OutsideLibraryRecommendation Card(
        int tmdbId,
        string title,
        int? releaseYear,
        params string[] seedKeys) =>
        new(
            tmdbId,
            title,
            releaseYear,
            null,
            "Recommended",
            [.. seedKeys.Select(key => new OutsideLibrarySeed(key, key))]);

    private static OutsideLibraryRecommendationContribution Marked(
        int markedTmdbId,
        int candidateTmdbId,
        OutsideLibraryChoice choice,
        string choiceTitle) =>
        new(
            new MovieId(markedTmdbId),
            choiceTitle,
            Review.None,
            false,
            false,
            candidateTmdbId,
            $"Candidate {candidateTmdbId}",
            2001,
            null,
            new OutsideLibraryMarkedSeed(markedTmdbId, choiceTitle, choice));

    private static IEnumerable<OutsideLibraryRecommendationContribution> Pair(
        int firstSourceId,
        int tmdbId,
        Review review,
        bool watched,
        bool watchlist,
        string title) =>
    [
        Contribution(firstSourceId, tmdbId, review, watched, watchlist, title),
        Contribution(firstSourceId + 1, tmdbId, review, watched, watchlist, title),
    ];

    private static OutsideLibraryRecommendationContribution Contribution(
        int sourceId,
        int tmdbId,
        Review review,
        bool watched,
        bool watchlist,
        string title) =>
        new(
            new MovieId(sourceId),
            $"Seed {sourceId}",
            review,
            watched,
            watchlist,
            tmdbId,
            title,
            2001,
            null);

    private static OutsideLibraryRecommendationSnapshot Snapshot(
        IEnumerable<OutsideLibraryRecommendationContribution> contributions) =>
        new([.. contributions], []);

    private static RecommendationOptions Options() =>
        new() { DiscoveryWeightLiked = 2, DiscoveryWeightWatched = 1 };
}
