using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class MovieMetadataTmdbTests
{
    private const string SharedTitle = "Shared title";

    [Fact]
    public void Constructor_RepeatedRecommendedIds_KeepsFirstOccurrenceOnly()
    {
        // act
        var metadata = new MovieMetadata(SharedTitle, recommendedTmdbIds: [604, 605, 604]);

        // assert
        metadata.RecommendedTmdbIds.ShouldBe([604, 605]);
    }

    [Fact]
    public void Constructor_EmptyRecommendedPage_IsAnEmptySuccessfulSet()
    {
        // act
        var metadata = new MovieMetadata(SharedTitle, recommendedTmdbIds: []);

        // assert
        metadata.RecommendedTmdbIds.ShouldNotBeNull();
        metadata.RecommendedTmdbIds.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositiveTmdbId_Throws(int tmdbId)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(
            () => new MovieMetadata(SharedTitle, tmdbId: tmdbId));

        // assert
        failure.ParamName.ShouldBe("tmdbId");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositiveRecommendedId_Throws(int recommendedTmdbId)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(
            () => new MovieMetadata(SharedTitle, recommendedTmdbIds: [recommendedTmdbId]));

        // assert
        failure.ActualValue.ShouldBe(recommendedTmdbId);
    }

    [Fact]
    public void WithSignals_PreservesTmdbIdentity()
    {
        // arrange
        var metadata = new MovieMetadata(SharedTitle, tmdbId: 603, recommendedTmdbIds: [604]);

        // act
        var replaced = metadata.WithSignals(new MovieSignalSnapshot(collectionAvailability: SignalAvailability.Available));

        // assert
        replaced.TmdbId.ShouldBe(603);
        replaced.RecommendedTmdbIds.ShouldBe([604]);
    }

    [Fact]
    public void WithTrailerKey_PreservesTmdbIdentity()
    {
        // arrange
        var metadata = new MovieMetadata(SharedTitle, tmdbId: 603, recommendedTmdbIds: [604]);

        // act
        var replaced = metadata.WithTrailerKey("dQw4w9WgXcQ");

        // assert
        replaced.TmdbId.ShouldBe(603);
        replaced.RecommendedTmdbIds.ShouldBe([604]);
    }

    [Fact]
    public void WithCollection_PreservesTmdbIdentity()
    {
        // arrange
        var metadata = new MovieMetadata(SharedTitle, tmdbId: 603, recommendedTmdbIds: [604]);

        // act
        var replaced = metadata.WithCollection(42, "The Collection");

        // assert
        replaced.TmdbId.ShouldBe(603);
        replaced.RecommendedTmdbIds.ShouldBe([604]);
    }

}
