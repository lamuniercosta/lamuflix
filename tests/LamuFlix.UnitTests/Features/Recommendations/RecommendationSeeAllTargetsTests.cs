using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationSeeAllTargetsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ForRecentAsync_UsesAddedDescendingQueryAndLibraryCount()
    {
        // arrange
        var catalog = CatalogReturningCount(42, out var queries);

        // act
        var target = await RecommendationSeeAllTargets.ForRecentAsync(catalog, CancellationToken.None);

        // assert
        target.Sort.ShouldBe(MovieSort.Added);
        target.Direction.ShouldBe(SortDirection.Descending);
        target.Count.ShouldBe(42);
        target.GenreIds.ShouldBeNull();
        target.DirectorId.ShouldBeNull();
        target.ActorIds.ShouldBeNull();
        queries.Single().Sort.ShouldBe(MovieSort.Added);
        queries.Single().Direction.ShouldBe(SortDirection.Descending);
    }

    [Fact]
    public async Task ForGenreAsync_UsesGenreIdsQueryAndCount()
    {
        // arrange
        var catalog = CatalogReturningCount(7, out var queries);

        // act
        var target = await RecommendationSeeAllTargets.ForGenreAsync(catalog, 10, CancellationToken.None);

        // assert
        target.GenreIds.ShouldNotBeNull().ShouldBe([10]);
        target.Count.ShouldBe(7);
        target.Sort.ShouldBeNull();
        queries.Single().GenreIds.ShouldBe([10]);
    }

    [Fact]
    public async Task ForDirectorAsync_UsesDirectorIdQueryAndCount()
    {
        // arrange
        var catalog = CatalogReturningCount(3, out var queries);

        // act
        var target = await RecommendationSeeAllTargets.ForDirectorAsync(catalog, 100, CancellationToken.None);

        // assert
        target.DirectorId.ShouldBe(100);
        target.Count.ShouldBe(3);
        queries.Single().DirectorId.ShouldBe(100);
    }

    [Fact]
    public async Task ForActorAsync_UsesActorIdsQueryAndCount()
    {
        // arrange
        var catalog = CatalogReturningCount(5, out var queries);

        // act
        var target = await RecommendationSeeAllTargets.ForActorAsync(catalog, 300, CancellationToken.None);

        // assert
        target.ActorIds.ShouldNotBeNull().ShouldBe([300]);
        target.Count.ShouldBe(5);
        queries.Single().ActorIds.ShouldBe([300]);
    }

    [Fact]
    public void OtherEightKinds_CarryNullSeeAll()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Watched Collection", watched: true, liked: true, year: 2000, collectionId: 10, collectionName: "Alpha", genres: ["Romance", "Comedy"], rating: 8.0m, runtime: 90),
            Entry(2, "Unwatched Short", year: 2001, collectionId: 10, collectionName: "Alpha", genres: ["Romance", "Comedy"], rating: 8.0m, runtime: 90),
            Entry(3, "Loved Nineties", watched: true, liked: true, year: 1995, genres: ["Drama"], rating: 9.0m),
        };
        var identities = new[] { Identities(3, genres: [new(10, "Drama")]) };
        var seed = Entry(9, "Seed", watched: true, liked: true);

        // act
        RecommendationCandidateRow?[] rows =
        [
            RecommendationRowCatalogPools.Series(entries),
            RecommendationRowSimilarityPools.BuildCandidate(seed, [Hit(2)]),
            RecommendationRowCatalogPools.Short(entries),
            RecommendationRowCatalogPools.HighlyRated(entries),
            RecommendationRowCatalogPools.RomcomsLoved(entries),
            RecommendationRowEntityPools.GenreLoved(
                [Entry(4, "Loved Drama", watched: true, liked: true, genres: ["Drama"])],
                [Identities(4, genres: [new(10, "Drama")])]).FirstOrDefault(),
            RecommendationRowCatalogPools.HighestRated(entries),
            RecommendationRowEntityPools.DecadeLoved(entries).FirstOrDefault(),
        ];

        // assert
        foreach (var row in rows)
        {
            row.ShouldNotBeNull();
            row.SeeAll.ShouldBeNull();
        }
        _ = identities;
    }

    private static IMovieCatalog CatalogReturningCount(int count, out List<MovieQuery> queries)
    {
        var captured = new List<MovieQuery>();
        queries = captured;
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                captured.Add(call.Arg<MovieQuery>());
                return Task.FromResult(new PagedResult<MovieSummary>([], count));
            });

        return catalog;
    }

    private static RecommendedMovie Hit(int id) =>
        new(
            new MovieSummary(
                new MovieId(id),
                "Hit",
                null,
                2000,
                100,
                8.0m,
                EnrichmentStatus.Enriched,
                false,
                false,
                Review.None),
            0.5,
            []);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        RecommendationEntityIdentity[]? genres = null) =>
        new(new MovieId(movieId), genres ?? [], [], []);

    private static RecommendationLibraryEntry Entry(
        int id,
        string title,
        bool watched = false,
        bool liked = false,
        int? year = null,
        int? collectionId = null,
        string? collectionName = null,
        string[]? genres = null,
        decimal? rating = null,
        int? runtime = null)
    {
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
            liked ? Review.Liked : Review.None);

        return new RecommendationLibraryEntry(features, summary);
    }
}
