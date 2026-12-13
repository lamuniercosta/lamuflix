using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using Xunit;
using SortDirection = LamuFlix.Core.Library.SortDirection;

namespace LamuFlix.IntegrationTests;

public sealed class RecommendationRowsEndpointTests(ApiHostFactory factory) : IClassFixture<ApiHostFactory>
{
    private const string RowsRoute = "/api/recommendations/rows";
    private const string ApplicationJson = "application/json";
    private const string ProblemDetailsJson = "application/problem+json";
    private const string SensitiveEvidence = "Same \"director\": A\\B <tag> & \nsecond line é";

    private static readonly string[] ExpectedKinds =
    [
        "series",
        "becauseYouLiked",
        "recent",
        "short",
        "genreToWatch",
        "highlyRated",
        "romcomsLoved",
        "genreLoved",
        "director",
        "actor",
        "highestRated",
        "decadeLoved",
    ];

    private readonly IQueryHandler<GetRecommendationRowsQuery, GetRecommendationRowsResult> rowsHandler =
        Substitute.For<IQueryHandler<GetRecommendationRowsQuery, GetRecommendationRowsResult>>();

    [Fact]
    public async Task GetRows_CraftedResult_SerializesAllTwelveKindsAsStringsWithFrozenWireShape()
    {
        // arrange
        HandlerReturns(new GetRecommendationRowsResult(true, CraftedRows()));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(RowsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ApplicationJson);
        body.GetProperty("hasSeeds").GetBoolean().ShouldBeTrue();
        var rows = body.GetProperty("rows").EnumerateArray().ToList();
        rows.Count.ShouldBe(12);

        foreach (var row in rows)
        {
            var kind = row.GetProperty("kind");
            kind.ValueKind.ShouldBe(JsonValueKind.String, row.GetRawText());
            ExpectedKinds.ShouldContain(kind.GetString());
            var ids = row.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("movie").GetProperty("id").GetInt32()).ToList();
            ids.Distinct().Count().ShouldBe(ids.Count);
        }

        rows.Select(row => row.GetProperty("kind").GetString())
            .ShouldBe(ExpectedKinds, ignoreOrder: true);

        var byKind = rows.ToDictionary(row => row.GetProperty("kind").GetString() ?? string.Empty);

        var because = byKind["becauseYouLiked"];
        because.GetProperty("key").GetString().ShouldBe("becauseYouLiked:123");
        because.GetProperty("rewatch").GetBoolean().ShouldBeFalse();
        because.GetProperty("subject").GetProperty("id").GetInt32().ShouldBe(123);
        because.GetProperty("subject").GetProperty("name").GetString().ShouldBe("Seed Title");
        because.GetProperty("seeAll").ValueKind.ShouldBe(JsonValueKind.Null);
        var becauseItem = because.GetProperty("items").EnumerateArray().First();
        becauseItem.GetProperty("evidence").GetString().ShouldBe(SensitiveEvidence);
        becauseItem.GetProperty("movie").GetProperty("title").GetString().ShouldBe("Hit Movie");
        becauseItem.GetProperty("movie").GetProperty("review").GetString().ShouldBe("none");

        var decade = byKind["decadeLoved"];
        decade.GetProperty("key").GetString().ShouldBe("decadeLoved:1990");
        decade.GetProperty("subject").GetProperty("id").GetInt32().ShouldBe(1990);
        decade.GetProperty("subject").GetProperty("name").ValueKind.ShouldBe(JsonValueKind.String);
        decade.GetProperty("subject").GetProperty("name").GetString().ShouldBe("1990");

        var recent = byKind["recent"];
        recent.GetProperty("key").GetString().ShouldBe("recent");
        recent.GetProperty("subject").ValueKind.ShouldBe(JsonValueKind.Null);
        var recentSeeAll = recent.GetProperty("seeAll");
        recentSeeAll.GetProperty("sort").GetString().ShouldBe("Added");
        recentSeeAll.GetProperty("direction").GetString().ShouldBe("Descending");
        recentSeeAll.GetProperty("count").GetInt32().ShouldBe(42);
        recentSeeAll.TryGetProperty("genreIds", out _).ShouldBeFalse();
        recentSeeAll.TryGetProperty("directorId", out _).ShouldBeFalse();
        recentSeeAll.TryGetProperty("actorIds", out _).ShouldBeFalse();
        recent.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("evidence").ValueKind)
            .ShouldAllBe(kind => kind == JsonValueKind.Null);

        var genreSeeAll = byKind["genreToWatch"].GetProperty("seeAll");
        genreSeeAll.GetProperty("genreIds").EnumerateArray().Select(id => id.GetInt32()).ShouldBe([10]);
        genreSeeAll.GetProperty("count").GetInt32().ShouldBe(7);
        genreSeeAll.TryGetProperty("sort", out _).ShouldBeFalse();

        var directorSeeAll = byKind["director"].GetProperty("seeAll");
        directorSeeAll.GetProperty("directorId").GetInt32().ShouldBe(55);
        directorSeeAll.GetProperty("count").GetInt32().ShouldBe(3);

        var actorSeeAll = byKind["actor"].GetProperty("seeAll");
        actorSeeAll.GetProperty("actorIds").EnumerateArray().Select(id => id.GetInt32()).ShouldBe([66]);
        actorSeeAll.GetProperty("count").GetInt32().ShouldBe(5);

        foreach (var kind in new[] { "series", "short", "highlyRated", "romcomsLoved", "genreLoved", "highestRated", "decadeLoved" })
        {
            byKind[kind].GetProperty("seeAll").ValueKind.ShouldBe(JsonValueKind.Null, kind);
        }
    }

    [Fact]
    public async Task GetRows_EmptyFeedWithSeeds_Returns200HasSeedsTrueRowsEmpty()
    {
        // arrange
        HandlerReturns(new GetRecommendationRowsResult(true, []));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(RowsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("hasSeeds").GetBoolean().ShouldBeTrue();
        body.GetProperty("rows").EnumerateArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task GetRows_SeedlessFeed_Returns200HasSeedsFalse()
    {
        // arrange
        HandlerReturns(new GetRecommendationRowsResult(false, []));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(RowsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("hasSeeds").GetBoolean().ShouldBeFalse();
        body.GetProperty("rows").EnumerateArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task GetRows_HandlerFault_Returns500ProblemDetailsWithTraceId()
    {
        // arrange
        rowsHandler.HandleAsync(Arg.Any<GetRecommendationRowsQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetRecommendationRowsResult>(new InvalidOperationException("boom")));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(RowsRoute, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        problem.GetProperty("status").GetInt32().ShouldBe(500);
        problem.TryGetProperty("traceId", out var traceId).ShouldBeTrue(problem.GetRawText());
        traceId.GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task GetRows_HandlerCancelled_NeverReturnsEmptySuccess()
    {
        // arrange
        using var source = new CancellationTokenSource();
        rowsHandler.HandleAsync(Arg.Any<GetRecommendationRowsQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetRecommendationRowsResult>(new OperationCanceledException(source.Token)));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        HttpResponseMessage? response = null;
        var propagated = false;
        try
        {
            response = await client.GetAsync(RowsRoute, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            propagated = true;
        }

        // assert
        if (propagated)
        {
            response.ShouldBeNull();
        }
        else
        {
            response.ShouldNotBeNull();
            response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        }
    }

    private void HandlerReturns(GetRecommendationRowsResult result) =>
        rowsHandler.HandleAsync(Arg.Any<GetRecommendationRowsQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(result));

    private WebApplicationFactory<Program> CreateHost() =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(rowsHandler));
            });
        });

    private static IReadOnlyList<RecommendationComposedRow> CraftedRows()
    {
        var subjectByKind = new Dictionary<string, RecommendationRowSubject?>
        {
            ["becauseYouLiked"] = new(123, "Seed Title"),
            ["genreToWatch"] = new(10, "Drama"),
            ["genreLoved"] = new(10, "Drama"),
            ["director"] = new(55, "Director Name"),
            ["actor"] = new(66, "Actor Name"),
            ["decadeLoved"] = new(1990, "1990"),
        };
        var seeAllByKind = new Dictionary<string, RecommendationSeeAllTarget?>
        {
            ["recent"] = new(null, null, null, MovieSort.Added, SortDirection.Descending, 42),
            ["genreToWatch"] = new([10], null, null, null, null, 7),
            ["director"] = new(null, 55, null, null, null, 3),
            ["actor"] = new(null, null, [66], null, null, 5),
        };

        var rows = new List<RecommendationComposedRow>();
        var movieId = 1000;
        foreach (var kindName in ExpectedKinds)
        {
            var kind = RecommendationRowKind.List.Single(candidate => candidate.Name == kindName);
            var subject = subjectByKind.GetValueOrDefault(kindName);
            var key = subject is null ? kindName : $"{kindName}:{subject.Id}";
            var evidence = kindName == "becauseYouLiked" ? SensitiveEvidence : null;
            var items = new[]
            {
                new RecommendationRowItem(Summary(movieId++, "Hit Movie"), evidence, 0.5),
                new RecommendationRowItem(Summary(movieId++, "Second Movie"), null, null),
            };
            rows.Add(new RecommendationComposedRow(
                kind,
                key,
                subject,
                seeAllByKind.GetValueOrDefault(kindName),
                kindName == "genreLoved",
                items));
        }

        return rows;
    }

    private static MovieSummary Summary(int id, string title) =>
        new(
            new MovieId(id),
            title,
            null,
            2000,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            false,
            Review.None);
}
