using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class MarkedTitleRecommendationConsumerTests(
    PostgresFixture fixture,
    SecondaryMetadataProviderProbe tmdb)
    : IClassFixture<PostgresFixture>, IClassFixture<SecondaryMetadataProviderProbe>, IAsyncLifetime
{
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private const int MarkedId = 901;
    private const string RecommendationsPath = "/3/movie/901/recommendations";

    private const string PageOneBody = """
        {
          "page": 1,
          "total_pages": 1,
          "total_results": 2,
          "results": [
            { "id": 911, "title": "First recommendation", "release_date": "1999-05-19", "poster_path": "/first.jpg" },
            { "id": 912, "title": "Second recommendation", "release_date": "2004-11-16", "poster_path": null }
          ]
        }
        """;

    private const string WrongPageBody = """
        {
          "page": 2,
          "total_pages": 2,
          "total_results": 1,
          "results": [
            { "id": 913, "title": "Later page", "release_date": "2010-01-01", "poster_path": "/later.jpg" }
          ]
        }
        """;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        tmdb.Reset();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task FetchAndReplace_FirstPage_StoresEveryFieldForEligibleLikedChoice()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded(
        [
            new MarkedTitleRecommendation(911, "First recommendation", 1999, "/first.jpg"),
            new MarkedTitleRecommendation(912, "Second recommendation", 2004, null),
        ]));

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(2);
        rows[0].MarkedTmdbId.ShouldBe(MarkedId);
        rows[0].RecommendedTmdbId.ShouldBe(911);
        rows[0].Title.ShouldBe("First recommendation");
        rows[0].ReleaseYear.ShouldBe(1999);
        rows[0].PosterPath.ShouldBe("/first.jpg");
        rows[1].RecommendedTmdbId.ShouldBe(912);
        rows[1].ReleaseYear.ShouldBe(2004);
        rows[1].PosterPath.ShouldBeNull();
    }

    [Fact]
    public async Task FetchAndReplace_RepeatedPage_ReplacesEarlierRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Watched, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(920, "Stale", 1990, null)], ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded(
            [new MarkedTitleRecommendation(921, "Fresh", 2020, "/fresh.jpg")]));

        // act
        await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].RecommendedTmdbId.ShouldBe(921);
        rows[0].Title.ShouldBe("Fresh");
    }

    [Fact]
    public async Task FetchAndReplace_EmptyPage_ClearsEarlierRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(930, "Old", null, null)], ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded([]));

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        (await RowsAsync(ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task FetchAndReplace_RepeatedRecommendedIds_KeepsFirstNormalizedOccurrence()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded(
        [
            new MarkedTitleRecommendation(940, "  First title  ", 2001, "/one.jpg"),
            new MarkedTitleRecommendation(940, "Duplicate", 2002, "/two.jpg"),
            new MarkedTitleRecommendation(941, "Other", null, null),
        ]));

        // act
        await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(2);
        rows[0].Title.ShouldBe("First title");
        rows[0].ReleaseYear.ShouldBe(2001);
        rows[0].PosterPath.ShouldBe("/one.jpg");
        rows[1].RecommendedTmdbId.ShouldBe(941);
    }

    [Fact]
    public async Task FetchAndReplace_NullOptionalMetadata_PersistsNulls()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Watched, ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded(
            [new MarkedTitleRecommendation(950, "No metadata", null, null)]));

        // act
        await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        var row = (await RowsAsync(ct)).Single();
        row.ReleaseYear.ShouldBeNull();
        row.PosterPath.ShouldBeNull();
    }

    [Fact]
    public async Task FetchAndReplace_AbsentOrNotInterestedChoice_DoesNotFetchOrWrite()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Succeeded(
            [new MarkedTitleRecommendation(960, "Should not be stored", 2000, null)]));
        var processor = Processor(context, fetcher);

        // act
        var absent = await processor.FetchAndReplaceAsync(MarkedId, ct);
        await SeedChoiceAsync(OutsideLibraryChoice.NotInterested, ct);
        var notInterested = await processor.FetchAndReplaceAsync(MarkedId, ct);

        // assert
        absent.ShouldBe(MarkedTitleRecommendationProcessResult.Noop());
        notInterested.ShouldBe(MarkedTitleRecommendationProcessResult.Noop());
        (await RowsAsync(ct)).ShouldBeEmpty();
        await fetcher.DidNotReceive().FetchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    public static TheoryData<EnrichmentFailureCategory> FailureCategories() => new()
    {
        EnrichmentFailureCategory.RateLimited,
        EnrichmentFailureCategory.ProviderUnavailable,
        EnrichmentFailureCategory.InvalidResponse,
        EnrichmentFailureCategory.QuotaExhausted,
    };

    [Theory]
    [MemberData(nameof(FailureCategories))]
    public async Task FetchAndReplace_FailedFetch_PreservesPriorPageAndReportsCategory(
        EnrichmentFailureCategory category)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Fetcher(MarkedTitleRecommendationFetchResult.Failed(category));

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Failed(category));
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("Prior page");
        rows[0].PosterPath.ShouldBe("/prior.jpg");
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(0);
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(ct)).ShouldBe(1);
    }

    [Fact]
    public async Task FetchAndReplace_TransientException_IsClassifiedAndRetriedSuccessfully()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(980, "Before retry", null, null)], ct);
        await using var context = fixture.CreateMigratedContext();
        var fetcher = Substitute.For<IMarkedTitleRecommendationFetcher>();
        fetcher.FetchAsync(MarkedId, Arg.Any<CancellationToken>())
            .Returns(
                Task.FromException<MarkedTitleRecommendationFetchResult>(
                    new HttpRequestException("temporary", null, System.Net.HttpStatusCode.ServiceUnavailable)),
                Task.FromResult(MarkedTitleRecommendationFetchResult.Succeeded(
                    [new MarkedTitleRecommendation(981, "After retry", 2011, "/after.jpg")])));
        var processor = Processor(context, fetcher);

        // act
        var failed = await processor.FetchAndReplaceAsync(MarkedId, ct);
        var category = failed.Failure.ShouldNotBeNull();
        EnrichmentRetryPolicy.Decide(category, 1, 3).ShouldNotBeNull();
        var succeeded = await processor.FetchAndReplaceAsync(MarkedId, ct);

        // assert
        category.ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        succeeded.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("After retry");
    }

    [Fact]
    public void RetryPolicy_ExhaustedAndNonRetryableFailures_Terminate()
    {
        EnrichmentRetryPolicy.Decide(EnrichmentFailureCategory.ProviderUnavailable, 3, 3).ShouldBeNull();
        EnrichmentRetryPolicy.Decide(EnrichmentFailureCategory.InvalidResponse, 1, 3).ShouldBeNull();
        EnrichmentRetryPolicy.Decide(EnrichmentFailureCategory.RateLimited, 1, 3)
            .ShouldNotBeNull().NextAttempt.ShouldBe(2);
    }

    [Fact]
    public async Task FetchMarkedTitle_PageOneResponse_StoresProviderFieldsAndRequestsFirstPage()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(930, "Stale", null, null)], ct);
        tmdb.StubPath(RecommendationsPath, 200, PageOneBody);
        await using var context = fixture.CreateMigratedContext();
        using var scope = tmdb.BuildServices().CreateScope();
        var fetcher = TmdbFetcher(scope);

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(2);
        rows[0].MarkedTmdbId.ShouldBe(MarkedId);
        rows[0].RecommendedTmdbId.ShouldBe(911);
        rows[0].Title.ShouldBe("First recommendation");
        rows[0].ReleaseYear.ShouldBe(1999);
        rows[0].PosterPath.ShouldBe("/first.jpg");
        rows[1].RecommendedTmdbId.ShouldBe(912);
        rows[1].ReleaseYear.ShouldBe(2004);
        rows[1].PosterPath.ShouldBeNull();
        tmdb.RequestPaths.ShouldContain(RecommendationsPath);
        tmdb.QueryValues("page").ShouldContain("1");
    }

    [Fact]
    public async Task FetchMarkedTitle_RateLimitedPage_IsRetryableThenExhaustedAndPreservesPriorRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        tmdb.StubPath(RecommendationsPath, 429, string.Empty);
        await using var context = fixture.CreateMigratedContext();
        using var scope = tmdb.BuildServices().CreateScope();
        var fetcher = TmdbFetcher(scope);

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        var category = result.Failure.ShouldNotBeNull();
        category.ShouldBe(EnrichmentFailureCategory.RateLimited);
        EnrichmentRetryPolicy.Decide(category, 1, 3).ShouldNotBeNull().NextAttempt.ShouldBe(2);
        EnrichmentRetryPolicy.Decide(category, 3, 3).ShouldBeNull();
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("Prior page");
        rows[0].PosterPath.ShouldBe("/prior.jpg");
        tmdb.RequestPaths.ShouldContain(RecommendationsPath);
    }

    [Fact]
    public async Task FetchMarkedTitle_WrongPageResponse_IsTerminalAndPreservesPriorRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        tmdb.StubPath(RecommendationsPath, 200, WrongPageBody);
        await using var context = fixture.CreateMigratedContext();
        using var scope = tmdb.BuildServices().CreateScope();
        var fetcher = TmdbFetcher(scope);

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        var category = result.Failure.ShouldNotBeNull();
        category.ShouldBe(EnrichmentFailureCategory.InvalidResponse);
        EnrichmentRetryPolicy.Decide(category, 1, 3).ShouldBeNull();
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("Prior page");
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(0);
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(ct)).ShouldBe(1);
        tmdb.RequestPaths.ShouldContain(RecommendationsPath);
    }

    [Fact]
    public async Task FetchMarkedTitle_NotFoundPage_CompletesWithNoRecommendations()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        tmdb.StubPath(RecommendationsPath, 404, string.Empty);
        await using var context = fixture.CreateMigratedContext();
        using var scope = tmdb.BuildServices().CreateScope();
        var fetcher = TmdbFetcher(scope);

        // act
        var result = await Processor(context, fetcher).FetchAndReplaceAsync(MarkedId, ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        (await RowsAsync(ct)).ShouldBeEmpty();
    }

    private static IMarkedTitleRecommendationFetcher TmdbFetcher(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IMarkedTitleRecommendationFetcher>();

    private static IMarkedTitleRecommendationFetcher Fetcher(MarkedTitleRecommendationFetchResult result)
    {
        var fetcher = Substitute.For<IMarkedTitleRecommendationFetcher>();
        fetcher.FetchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(result);
        return fetcher;
    }

    private static MarkedTitleRecommendationProcessor Processor(
        LamuFlixDbContext context,
        IMarkedTitleRecommendationFetcher fetcher) =>
        new(context, new EfOutsideLibraryChoiceStore(context, TimeProvider.System), fetcher);

    private async Task SeedChoiceAsync(OutsideLibraryChoice choice, CancellationToken ct)
    {
        await using var context = fixture.CreateMigratedContext();
        context.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = MarkedId,
            Choice = choice,
            Title = "Marked title",
            RecordedAtUtc = RecordedAt,
        });
        await context.SaveChangesAsync(ct);
    }

    private async Task SeedRowsAsync(IReadOnlyList<MarkedTitleRecommendation> recommendations, CancellationToken ct)
    {
        await using var context = fixture.CreateMigratedContext();
        context.MarkedTitleRecommendations.AddRange(recommendations.Select(recommendation =>
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = MarkedId,
                RecommendedTmdbId = recommendation.RecommendedTmdbId,
                Title = recommendation.Title,
                ReleaseYear = recommendation.ReleaseYear,
                PosterPath = recommendation.PosterPath,
            }));
        await context.SaveChangesAsync(ct);
    }

    private async Task<List<MarkedTitleRecommendationRecord>> RowsAsync(CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.MarkedTitleRecommendations.AsNoTracking()
            .Where(row => row.MarkedTmdbId == MarkedId)
            .OrderBy(row => row.RecommendedTmdbId)
            .ToListAsync(ct);
    }
}
