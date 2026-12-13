using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowCatalogPoolsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Series_UnwatchedInWatchedCollection_OrderedByCollectionThenYearNullLast()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Watched Alpha", watched: true, year: 2000, collectionId: 10, collectionName: "Alpha"),
            Entry(2, "Alpha Later", year: 2005, collectionId: 10, collectionName: "Alpha"),
            Entry(3, "Alpha Earlier", year: 1999, collectionId: 10, collectionName: "Alpha"),
            Entry(4, "Alpha No Year", collectionId: 10, collectionName: "Alpha"),
            Entry(5, "Beta One", year: 1990, collectionId: 20, collectionName: "Beta"),
            Entry(6, "Watched Beta", watched: true, year: 1991, collectionId: 20, collectionName: "Beta"),
            Entry(7, "Lonely Unwatched", year: 2001, collectionId: 30, collectionName: "Lonely"),
            Entry(8, "Disliked Alpha", review: Review.Disliked, year: 1998, collectionId: 10, collectionName: "Alpha"),
            Entry(9, "Watched Alpha Two", watched: true, year: 2010, collectionId: 10, collectionName: "Alpha"),
        };

        // act
        var row = RecommendationRowCatalogPools.Series(entries);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.Series);
        row.Subject.ShouldBeNull();
        row.SeeAll.ShouldBeNull();
        row.Key.ShouldBe("series");
        ItemIds(row).ShouldBe([3, 2, 4, 5]);
    }

    [Fact]
    public void Series_NoWatchedCollection_ReturnsNoRow()
    {
        // arrange
        var entries = new[] { Entry(1, "One", year: 2000, collectionId: 10, collectionName: "Alpha") };

        // act / assert
        RecommendationRowCatalogPools.Series(entries).ShouldBeNull();
    }

    [Fact]
    public async Task RecentAsync_FromBrowsePort_PreservesBrowseOrderExcludesDislikedAndCountsLibraryTotal()
    {
        // arrange
        var catalog = Substitute.For<IMovieCatalog>();
        var films = new[]
        {
            Summary(3, "Newest", review: Review.None),
            Summary(2, "Middle Disliked", review: Review.Disliked),
            Summary(1, "Oldest Watched", watched: true),
        };
        MovieQuery? captured = null;
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                captured = call.Arg<MovieQuery>();
                return Task.FromResult(new PagedResult<MovieSummary>([.. films], films.Length));
            });

        // act
        var row = await RecommendationRowCatalogPools.RecentAsync(catalog, CancellationToken.None);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.Recent);
        row.Subject.ShouldBeNull();
        ItemIds(row).ShouldBe([3, 1]);
        row.SeeAll.ShouldNotBeNull();
        row.SeeAll.Sort.ShouldBe(MovieSort.Added);
        row.SeeAll.Direction.ShouldBe(SortDirection.Descending);
        row.SeeAll.Count.ShouldBe(3);
        captured.ShouldNotBeNull();
        captured.Sort.ShouldBe(MovieSort.Added);
        captured.Direction.ShouldBe(SortDirection.Descending);
    }

    [Fact]
    public async Task RecentAsync_EmptyBrowse_ReturnsNoRow()
    {
        // arrange
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PagedResult<MovieSummary>([], 0)));

        // act / assert
        (await RecommendationRowCatalogPools.RecentAsync(catalog, CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public void Short_UnwatchedAtMost100Minutes_RatingOrderUnratedLast()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Exactly Hundred", rating: 8.0m, runtime: 100),
            Entry(2, "Ninety Nine", rating: 9.0m, runtime: 99),
            Entry(3, "Unrated Short", runtime: 80),
            Entry(4, "Too Long", rating: 9.5m, runtime: 101),
            Entry(5, "Watched Short", watched: true, rating: 9.5m, runtime: 50),
            Entry(6, "Disliked Short", review: Review.Disliked, rating: 9.5m, runtime: 50),
            Entry(7, "No Runtime", rating: 9.5m),
        };

        // act
        var row = RecommendationRowCatalogPools.Short(entries);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.Short);
        row.SeeAll.ShouldBeNull();
        ItemIds(row).ShouldBe([2, 1, 3]);
    }

    [Fact]
    public void HighlyRated_UnwatchedAtLeast75_RatingOrderThenTitle()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Boundary", rating: 7.5m),
            Entry(2, "Top", rating: 9.0m),
            Entry(3, "Below", rating: 7.4m),
            Entry(4, "Watched Top", watched: true, rating: 9.9m),
            Entry(5, "Disliked Top", review: Review.Disliked, rating: 9.9m),
            Entry(6, "Another Top", rating: 9.0m),
        };

        // act
        var row = RecommendationRowCatalogPools.HighlyRated(entries);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.HighlyRated);
        ItemIds(row).ShouldBe([6, 2, 1]);
    }

    [Fact]
    public void RomcomsLoved_LikedWatchedRomanceAndComedy_RatingOrder()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Both Loved", watched: true, liked: true, rating: 8.0m, genres: ["Romance", "Comedy"]),
            Entry(2, "Romance Only", watched: true, liked: true, rating: 9.0m, genres: ["Romance"]),
            Entry(3, "Both Unwatched", liked: true, rating: 9.0m, genres: ["Romance", "Comedy"]),
            Entry(4, "Both Not Liked", watched: true, rating: 9.0m, genres: ["Romance", "Comedy"]),
            Entry(5, "Both Disliked", watched: true, review: Review.Disliked, rating: 9.0m, genres: ["Romance", "Comedy"]),
            Entry(6, "Both Loved Better", watched: true, liked: true, rating: 8.5m, genres: ["comedy", "Romance", "Drama"]),
        };

        // act
        var row = RecommendationRowCatalogPools.RomcomsLoved(entries);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.RomcomsLoved);
        ItemIds(row).ShouldBe([6, 1]);
    }

    [Fact]
    public void HighestRated_LikedFilms_RatingOrderUnratedLastExcludesDisliked()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Liked Low", liked: true, rating: 7.0m),
            Entry(2, "Liked Top Watched", watched: true, liked: true, rating: 9.0m),
            Entry(3, "Liked Unrated", liked: true),
            Entry(4, "Not Liked", rating: 9.9m),
            Entry(5, "Disliked", review: Review.Disliked, rating: 9.9m),
        };

        // act
        var row = RecommendationRowCatalogPools.HighestRated(entries);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.HighestRated);
        row.Key.ShouldBe("highestRated");
        ItemIds(row).ShouldBe([2, 1, 3]);
    }

    [Fact]
    public void CatalogPools_EmptyLibrary_ReturnNoRow()
    {
        // arrange
        var entries = Array.Empty<RecommendationLibraryEntry>();

        // act / assert
        RecommendationRowCatalogPools.Series(entries).ShouldBeNull();
        RecommendationRowCatalogPools.Short(entries).ShouldBeNull();
        RecommendationRowCatalogPools.HighlyRated(entries).ShouldBeNull();
        RecommendationRowCatalogPools.RomcomsLoved(entries).ShouldBeNull();
        RecommendationRowCatalogPools.HighestRated(entries).ShouldBeNull();
    }

    private static int[] ItemIds(RecommendationCandidateRow row) =>
        [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static MovieSummary Summary(
        int id,
        string title,
        bool watched = false,
        Review? review = null) =>
        new(
            new MovieId(id),
            title,
            null,
            2000,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            watched,
            review ?? Review.None);

    private static RecommendationLibraryEntry Entry(
        int id,
        string title,
        bool watched = false,
        bool liked = false,
        Review? review = null,
        decimal? rating = null,
        int? runtime = null,
        int? year = null,
        string[]? genres = null,
        int? collectionId = null,
        string? collectionName = null)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var features = new MovieFeatures(
            genres: genres ?? [],
            releaseYear: year is null ? null : new ReleaseYear(year.Value, Now),
            runtime: runtime is null ? null : new Runtime(runtime.Value),
            imdbRating: rating is null ? null : new ImdbRating(rating.Value),
            collectionId: collectionId,
            collectionName: collectionName);
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            year,
            runtime,
            rating,
            EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }
}
