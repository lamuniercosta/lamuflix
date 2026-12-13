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
