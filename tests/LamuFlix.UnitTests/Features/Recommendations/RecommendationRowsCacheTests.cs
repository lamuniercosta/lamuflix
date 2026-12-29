using System;
using System.Collections.Generic;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowsCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TryGet_NullVersion_ThrowsArgumentNullExceptionWithParamName()
    {
        // arrange
        var cache = new RecommendationRowsCache();

        // act / assert
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        var exception = Should.Throw<ArgumentNullException>(() => cache.TryGet(null!, Now, out _));
        exception.ParamName.ShouldBe("version");
    }

    [Fact]
    public void Store_NullVersion_ThrowsArgumentNullExceptionWithParamName()
    {
        // arrange
        var cache = new RecommendationRowsCache();
        var result = new GetRecommendationRowsResult(false, []);

        // act / assert
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        var exception = Should.Throw<ArgumentNullException>(() => cache.Store(null!, Now, result));
        exception.ParamName.ShouldBe("version");
    }

    [Fact]
    public void Store_NullResult_ThrowsArgumentNullExceptionWithParamName()
    {
        // arrange
        var cache = new RecommendationRowsCache();

        // act / assert
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        var exception = Should.Throw<ArgumentNullException>(() => cache.Store("v1", Now, null!));
        exception.ParamName.ShouldBe("result");
    }

    [Fact]
    public void Store_WithRows_TryGetReturnsEveryFieldOfTheCachedAnswer()
    {
        // arrange
        var cache = new RecommendationRowsCache();
        var (result, _) = BuildResultWithRows();

        // act
        cache.Store("v1", Now, result);
        var found = cache.TryGet("v1", Now, out var cached);

        // assert
        found.ShouldBeTrue();
        cached.ShouldNotBeNull();
        cached.HasSeeds.ShouldBeTrue();
        cached.Rows.Count.ShouldBe(2);
        var first = cached.Rows[0];
        first.Kind.ShouldBe(RecommendationRowKind.GenreLoved);
        first.Key.ShouldBe("genreLoved:7");
        first.Subject.ShouldBe(new RecommendationRowSubject(7, "Drama"));
        first.Rewatch.ShouldBeFalse();
        first.SeeAll.ShouldNotBeNull();
        first.SeeAll.GenreIds.ShouldBe([1, 2]);
        first.SeeAll.DirectorId.ShouldBe(9);
        first.SeeAll.ActorIds.ShouldBe([3, 4]);
        first.SeeAll.Sort.ShouldBe(MovieSort.Rating);
        first.SeeAll.Direction.ShouldBe(SortDirection.Descending);
        first.SeeAll.Count.ShouldBe(42);
        first.Items.Count.ShouldBe(2);
        first.Items[0].Movie.Id.ShouldBe(new MovieId(11));
        first.Items[0].Movie.Title.ShouldBe("First Film");
        first.Items[0].Evidence.ShouldBe("because");
        first.Items[0].Score.ShouldBe(1.5);
        first.Items[1].Movie.Id.ShouldBe(new MovieId(12));
        first.Items[1].Movie.Title.ShouldBe("Second Film");
        first.Items[1].Evidence.ShouldBeNull();
        first.Items[1].Score.ShouldBeNull();
        var second = cached.Rows[1];
        second.Kind.ShouldBe(RecommendationRowKind.Recent);
        second.Key.ShouldBe("recent");
        second.Subject.ShouldBeNull();
        second.SeeAll.ShouldBeNull();
        second.Rewatch.ShouldBeTrue();
        second.Items.Count.ShouldBe(1);
        second.Items[0].Movie.Id.ShouldBe(new MovieId(13));
        second.Items[0].Movie.Title.ShouldBe("Third Film");
        second.Items[0].Evidence.ShouldBe("again");
        second.Items[0].Score.ShouldBe(2.5);
    }

    [Fact]
    public void Store_CallerMutatesOriginalListsAfterwards_CachedAnswerUnchanged()
    {
        // arrange
        var cache = new RecommendationRowsCache();
        var (result, lists) = BuildResultWithRows();
        cache.Store("v1", Now, result);

        // act
        lists.Rows.Add(new RecommendationComposedRow(
            RecommendationRowKind.Recent, "bogus", null, null, false, []));
        lists.FirstItems.Add(new RecommendationRowItem(Summary(99, "Bogus Film"), "bogus", 9.9));
        lists.GenreIds.Add(99);
        lists.ActorIds.Clear();

        // assert
        cache.TryGet("v1", Now, out var cached).ShouldBeTrue();
        cached.ShouldNotBeNull();
        cached.Rows.Count.ShouldBe(2);
        cached.Rows.ShouldAllBe(row => row.Key != "bogus");
        var first = cached.Rows[0];
        first.Items.Count.ShouldBe(2);
        first.Items.ShouldAllBe(item => item.Movie.Title != "Bogus Film");
        first.SeeAll.ShouldNotBeNull();
        first.SeeAll.GenreIds.ShouldBe([1, 2]);
        first.SeeAll.ActorIds.ShouldBe([3, 4]);
    }

    private static (GetRecommendationRowsResult Result, Lists Lists) BuildResultWithRows()
    {
        var genreIds = new List<int> { 1, 2 };
        var actorIds = new List<int> { 3, 4 };
        var firstItems = new List<RecommendationRowItem>
        {
            new(Summary(11, "First Film"), "because", 1.5),
            new(Summary(12, "Second Film"), null, null),
        };
        var secondItems = new List<RecommendationRowItem>
        {
            new(Summary(13, "Third Film"), "again", 2.5),
        };
        var rows = new List<RecommendationComposedRow>
        {
            new(
                RecommendationRowKind.GenreLoved,
                "genreLoved:7",
                new RecommendationRowSubject(7, "Drama"),
                new RecommendationSeeAllTarget(
                    genreIds, 9, actorIds, MovieSort.Rating, SortDirection.Descending, 42),
                false,
                firstItems),
            new(
                RecommendationRowKind.Recent,
                "recent",
                null,
                null,
                true,
                secondItems),
        };
        return (new GetRecommendationRowsResult(true, rows), new Lists(rows, firstItems, genreIds, actorIds));
    }

    private static MovieSummary Summary(int id, string title) => new(
        new MovieId(id), title, null, null, null, 8m, EnrichmentStatus.Enriched, false, false, Review.None);

    private sealed record Lists(
        List<RecommendationComposedRow> Rows,
        List<RecommendationRowItem> FirstItems,
        List<int> GenreIds,
        List<int> ActorIds);
}
