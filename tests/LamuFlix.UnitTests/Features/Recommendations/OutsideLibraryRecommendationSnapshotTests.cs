using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryRecommendationSnapshotTests
{
    [Fact]
    public void WithoutChosenIds_EmptySet_ReturnsSameInstance()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            [Contribution(201), Contribution(202)],
            [],
            [new OutsideLibraryRecommendation(201, "First", 2001, null, "Reason")]);

        // act
        var result = snapshot.WithoutChosenIds(new HashSet<int>());

        // assert
        ReferenceEquals(snapshot, result).ShouldBeTrue();
        result.Contributions.Select(contribution => contribution.TmdbId).ShouldBe([201, 202]);
    }

    [Fact]
    public void WithoutChosenIds_ChosenContribution_RemovesItFromContributions()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            [Contribution(201), Contribution(202)],
            [new OutsideLibraryMovieIdentity(201, "First", 2001)]);

        // act
        var result = snapshot.WithoutChosenIds(new HashSet<int> { 201 });

        // assert
        result.Contributions.Select(contribution => contribution.TmdbId).ShouldBe([202]);
        result.Library.Select(identity => identity.TmdbId).ShouldBe([201]);
    }

    [Fact]
    public void WithoutChosenIds_NullAdmittedCards_RemainsNull()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot([Contribution(201), Contribution(202)], []);

        // act
        var result = snapshot.WithoutChosenIds(new HashSet<int> { 201 });

        // assert
        result.AdmittedCards.ShouldBeNull();
        result.Contributions.Select(contribution => contribution.TmdbId).ShouldBe([202]);
    }

    [Fact]
    public void WithoutChosenIds_AdmittedCards_RemovesChosenCards()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            [Contribution(201), Contribution(202)],
            [],
            [
                new OutsideLibraryRecommendation(201, "First", 2001, null, "Reason"),
                new OutsideLibraryRecommendation(202, "Second", 2002, null, "Reason"),
            ]);

        // act
        var result = snapshot.WithoutChosenIds(new HashSet<int> { 201 });

        // assert
        result.AdmittedCards.ShouldNotBeNull();
        result.AdmittedCards.Select(card => card.TmdbId).ShouldBe([202]);
        result.Contributions.Select(contribution => contribution.TmdbId).ShouldBe([202]);
    }

    [Fact]
    public void WithoutChosenIds_UnchosenId_PreservesContributionsAndCards()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            [Contribution(201)],
            [],
            [new OutsideLibraryRecommendation(201, "First", 2001, null, "Reason")]);

        // act
        var result = snapshot.WithoutChosenIds(new HashSet<int> { 999 });

        // assert
        result.Contributions.Select(contribution => contribution.TmdbId).ShouldBe([201]);
        result.AdmittedCards.ShouldNotBeNull();
        result.AdmittedCards.Select(card => card.TmdbId).ShouldBe([201]);
    }

    private static OutsideLibraryRecommendationContribution Contribution(int tmdbId) =>
        new(
            new MovieId(tmdbId),
            $"Seed {tmdbId}",
            Review.Liked,
            false,
            false,
            tmdbId,
            $"Candidate {tmdbId}",
            2001,
            null);
}
