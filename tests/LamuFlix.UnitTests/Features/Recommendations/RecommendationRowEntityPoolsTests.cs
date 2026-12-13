using System;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowEntityPoolsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GenreToWatch_OneRowPerGenre_UnwatchedInRatingOrderWithGenreSubject()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Drama Unwatched", rating: 8.0m),
            Entry(2, "Drama Watched", watched: true, rating: 9.5m),
            Entry(3, "Drama Disliked", review: Review.Disliked, rating: 9.9m),
            Entry(4, "Comedy Unwatched", rating: 9.0m),
            Entry(5, "Horror Watched Only", watched: true, rating: 9.0m),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")]),
            Identities(2, genres: [Facet(10, "Drama")]),
            Identities(3, genres: [Facet(10, "Drama")]),
            Identities(4, genres: [Facet(20, "Comedy")]),
            Identities(5, genres: [Facet(30, "Horror")]),
        };

        // act
        var rows = RecommendationRowEntityPools.GenreToWatch(entries, identities);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Kind.ShouldBe(RecommendationRowKind.GenreToWatch);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(10, "Drama"));
        rows[0].Key.ShouldBe("genreToWatch:10");
        ItemIds(rows[0]).ShouldBe([1]);
        rows[1].Subject.ShouldBe(new RecommendationRowSubject(20, "Comedy"));
        ItemIds(rows[1]).ShouldBe([4]);
    }

    [Fact]
    public void GenreLoved_OneRowPerGenre_LikedWatchedInRatingOrder()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Drama Loved Low", watched: true, liked: true, rating: 7.0m),
            Entry(2, "Drama Loved Top", watched: true, liked: true, rating: 9.0m),
            Entry(3, "Drama Loved Unwatched", liked: true, rating: 9.9m),
            Entry(4, "Drama Watched Not Liked", watched: true, rating: 9.9m),
            Entry(5, "Comedy Loved", watched: true, liked: true, rating: 8.0m),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")]),
            Identities(2, genres: [Facet(10, "Drama")]),
            Identities(3, genres: [Facet(10, "Drama")]),
            Identities(4, genres: [Facet(10, "Drama")]),
            Identities(5, genres: [Facet(20, "Comedy")]),
        };

        // act
        var rows = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(10, "Drama"));
        rows[0].SeeAll.ShouldBeNull();
        ItemIds(rows[0]).ShouldBe([2, 1]);
        ItemIds(rows[1]).ShouldBe([5]);
    }

    [Fact]
    public void DecadeLoved_OneRowPerDecade_LikedInRatingOrderSingleFilmDecadeIncluded()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Nineties Top", liked: true, rating: 9.0m, year: 1994),
            Entry(2, "Nineties Low", liked: true, rating: 7.0m, year: 1991),
            Entry(3, "Eighties Only", liked: true, rating: 8.0m, year: 1985),
            Entry(4, "Nineties Not Liked", rating: 9.9m, year: 1999),
            Entry(5, "Nineties Disliked", review: Review.Disliked, rating: 9.9m, year: 1998),
            Entry(6, "No Year Liked", liked: true, rating: 9.9m),
        };

        // act
        var rows = RecommendationRowEntityPools.DecadeLoved(entries);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(1980, "1980"));
        rows[0].Key.ShouldBe("decadeLoved:1980");
        ItemIds(rows[0]).ShouldBe([3]);
        rows[1].Subject.ShouldBe(new RecommendationRowSubject(1990, "1990"));
        ItemIds(rows[1]).ShouldBe([1, 2]);
    }

    [Fact]
    public void Director_AtLeastThreeFilmsAndOneLiked_PartitionUnwatchedLikedWatchedOtherWatched()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Unwatched Low", rating: 7.0m),
            Entry(2, "Unwatched Top", rating: 9.0m),
            Entry(3, "Liked Watched", watched: true, liked: true, rating: 8.0m),
            Entry(4, "Other Watched", watched: true, rating: 9.5m),
            Entry(5, "Disliked Watched", watched: true, review: Review.Disliked, rating: 9.9m),
            Entry(6, "Other Director Film", rating: 9.9m),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(100, "Director A")]),
            Identities(2, directors: [Facet(100, "Director A")]),
            Identities(3, directors: [Facet(100, "Director A")]),
            Identities(4, directors: [Facet(100, "Director A")]),
            Identities(5, directors: [Facet(100, "Director A")]),
            Identities(6, directors: [Facet(200, "Director B")]),
        };

        // act
        var rows = RecommendationRowEntityPools.Director(entries, identities);

        // assert
        rows.Count.ShouldBe(1);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(100, "Director A"));
        rows[0].Key.ShouldBe("director:100");
        ItemIds(rows[0]).ShouldBe([2, 1, 3, 4]);
    }

    [Fact]
    public void Director_LessThanThreeFilmsOrNoLiked_ProducesNoRow()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "One", liked: true),
            Entry(2, "Two"),
            Entry(3, "Three No Likes"),
            Entry(4, "Four No Likes"),
            Entry(5, "Five No Likes"),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(100, "Director A")]),
            Identities(2, directors: [Facet(100, "Director A")]),
            Identities(3, directors: [Facet(200, "Director B")]),
            Identities(4, directors: [Facet(200, "Director B")]),
            Identities(5, directors: [Facet(200, "Director B")]),
        };

        // act / assert
        RecommendationRowEntityPools.Director(entries, identities).ShouldBeEmpty();
    }

    [Fact]
    public void Actor_UsesMainCastIdentitiesOnly_PartitionAndSubject()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Leading Unwatched", rating: 8.0m),
            Entry(2, "Leading Liked Watched", watched: true, liked: true, rating: 7.0m),
            Entry(3, "Leading Other Watched", watched: true, rating: 9.0m),
            Entry(4, "FullCast Only Film", rating: 9.9m),
            Entry(5, "Another Leading", rating: 9.5m),
        };
        var identities = new[]
        {
            Identities(1, actors: [Facet(300, "Actor A")]),
            Identities(2, actors: [Facet(300, "Actor A")]),
            Identities(3, actors: [Facet(300, "Actor A")]),
            Identities(4, actors: [Facet(400, "Actor B")]),
            Identities(5, actors: [Facet(300, "Actor A")]),
        };

        // act
        var rows = RecommendationRowEntityPools.Actor(entries, identities);

        // assert
        rows.Count.ShouldBe(1);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(300, "Actor A"));
        rows[0].Key.ShouldBe("actor:300");
        ItemIds(rows[0]).ShouldBe([5, 1, 2, 3]);
    }

    [Fact]
    public void Actor_OnlyTwoMainCastFilms_ReturnsNoRowEvenWithFullCastElsewhere()
    {
        // arrange
        var entries = new[] { Entry(1, "One"), Entry(2, "Two", liked: true), Entry(3, "Three") };
        var identities = new[]
        {
            Identities(1, actors: [Facet(300, "Actor A")]),
            Identities(2, actors: [Facet(300, "Actor A")]),
        };

        // act / assert
        RecommendationRowEntityPools.Actor(entries, identities).ShouldBeEmpty();
    }

    [Fact]
    public void EntityPools_EmptyInputs_ProduceNoRows()
    {
        // arrange
        var entries = Array.Empty<RecommendationLibraryEntry>();
        var identities = Array.Empty<RecommendationLibraryEntryIdentities>();

        // act / assert
        RecommendationRowEntityPools.GenreToWatch(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.GenreLoved(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.DecadeLoved(entries).ShouldBeEmpty();
        RecommendationRowEntityPools.Director(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.Actor(entries, identities).ShouldBeEmpty();
    }

    private static int[] ItemIds(RecommendationCandidateRow row) =>
        [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static RecommendationEntityIdentity Facet(int id, string name) => new(id, name);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        RecommendationEntityIdentity[]? genres = null,
        RecommendationEntityIdentity[]? directors = null,
        RecommendationEntityIdentity[]? actors = null) =>
        new(
            new MovieId(movieId),
            genres ?? [],
            directors ?? [],
            actors ?? []);

    private static RecommendationLibraryEntry Entry(
        int id,
        string title,
        bool watched = false,
        bool liked = false,
        Review? review = null,
        decimal? rating = null,
        int? year = null)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var features = new MovieFeatures(
            releaseYear: year is null ? null : new ReleaseYear(year.Value, Now),
            imdbRating: rating is null ? null : new ImdbRating(rating.Value));
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            year,
            100,
            rating,
            EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }
}
