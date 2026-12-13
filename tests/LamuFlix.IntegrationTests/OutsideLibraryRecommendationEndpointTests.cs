using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class OutsideLibraryRecommendationEndpointTests(ApiHostFactory factory) : IClassFixture<ApiHostFactory>
{
    private const string Route = "/api/recommendations/not-in-library";
    private const string ForYouRoute = "/api/recommendations/for-you";
    private const string RelatedRoute = "/api/movies/7/recommendations";

    private readonly IMovieRepository movies = Substitute.For<IMovieRepository>();
    private readonly IQueryHandler<GetOutsideLibraryRecommendationsQuery, GetOutsideLibraryRecommendationsResult> handler =
        Substitute.For<IQueryHandler<GetOutsideLibraryRecommendationsQuery, GetOutsideLibraryRecommendationsResult>>();
    private readonly IQueryHandler<GetForYouRecommendationsQuery, ForYouRecommendationsPage> forYouHandler =
        Substitute.For<IQueryHandler<GetForYouRecommendationsQuery, ForYouRecommendationsPage>>();
    private readonly IQueryHandler<GetRecommendationsQuery, ImmutableList<RecommendedMovie>> relatedHandler =
        Substitute.For<IQueryHandler<GetRecommendationsQuery, ImmutableList<RecommendedMovie>>>();

    public static TheoryData<string> InvalidRequests => new()
    {
        "?page=",
        "?page=%20%20",
        "?page=abc",
        "?page=1.5",
        "?page=0",
        "?page=-1",
        "?page=999999999999999999999",
        "?page=1&page=2",
        "?pageSize=",
        "?pageSize=%20",
        "?pageSize=abc",
        "?pageSize=0",
        "?pageSize=101",
        "?pageSize=-5",
        "?pageSize=1&pageSize=2",
        "?sort=",
        "?sort=%20",
        "?sort=Match",
        "?sort=MATCH",
        "?sort=bogus",
        "?sort=title&sort=year",
        "?seed=",
        "?seed=movie%3A",
        "?seed=movie%3A0",
        "?seed=movie%3A01",
        "?seed=Movie%3A1",
        "?seed=tmdb%3Aabc",
        "?seed=foo%3A1",
        "?seed=movie%3A999999999999999999999",
        "?seed=movie%3A2147483648",
        "?seed=movie%3A1&seed=foo%3A2",
        "?seed=movie%3A1&seed=",
        "?decade=",
        "?decade=202",
        "?decade=2025",
        "?decade=1995",
        "?decade=abcd",
        "?decade=10000",
        "?decade=0199",
        "?decade=-1990",
        "?decade=1990&decade=2025",
        "?decade=1990&decade=",
    };

    public static TheoryData<string> InvalidRequestsWhileTmdbDisabled => new()
    {
        "?page=0",
        "?page=1&page=2",
        "?pageSize=101",
        "?sort=bogus",
        "?seed=foo%3A1",
        "?decade=2025",
    };

    [Fact]
    public async Task GetNotInLibrary_Configured_ReturnsPagedEnvelopeWithOnlyTheContractFields()
    {
        // arrange
        OutsideHandlerReturns(new OutsideLibraryPageResult(
            [
                Card(101, "<b>Array</b>", 1979, "/abc123.jpg", "Recommended for Alien and Heat",
                    new OutsideLibrarySeed("movie:7", "Alien"), new OutsideLibrarySeed("tmdb:9", "Marked Title")),
                Card(102, "Sequel", null, null, "Recommended for Alien and Heat"),
            ],
            Page: 2,
            PageSize: 2,
            TotalCount: 5,
            Facets: new OutsideLibraryPageFacets(
                [new OutsideLibrarySeedFacet("movie:7", "Alien", 3)],
                [new OutsideLibraryDecadeFacet(1970, 4)])));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?page=2&pageSize=2", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        body.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["items", "page", "pageSize", "totalCount", "facets"], ignoreOrder: true);
        body.GetProperty("page").GetInt32().ShouldBe(2);
        body.GetProperty("pageSize").GetInt32().ShouldBe(2);
        body.GetProperty("totalCount").GetInt32().ShouldBe(5);
        var facets = body.GetProperty("facets");
        facets.EnumerateObject().Select(property => property.Name).ShouldBe(["seeds", "decades"], ignoreOrder: true);
        var seedFacet = facets.GetProperty("seeds")[0];
        seedFacet.EnumerateObject().Select(property => property.Name).ShouldBe(["key", "title", "count"], ignoreOrder: true);
        seedFacet.GetProperty("key").GetString().ShouldBe("movie:7");
        seedFacet.GetProperty("count").GetInt32().ShouldBe(3);
        var decadeFacet = facets.GetProperty("decades")[0];
        decadeFacet.EnumerateObject().Select(property => property.Name).ShouldBe(["decade", "count"], ignoreOrder: true);
        decadeFacet.GetProperty("decade").GetInt32().ShouldBe(1970);
        var items = body.GetProperty("items");
        items.ValueKind.ShouldBe(JsonValueKind.Array);
        items.GetArrayLength().ShouldBe(2);
        items[0].EnumerateObject().Select(property => property.Name).ShouldBe(
            ["tmdbId", "title", "releaseYear", "posterPath", "reason", "seeds"], ignoreOrder: true);
        items[0].GetProperty("tmdbId").GetInt32().ShouldBe(101);
        items[0].GetProperty("title").GetString().ShouldBe("<b>Array</b>");
        items[0].GetProperty("releaseYear").GetInt32().ShouldBe(1979);
        items[0].GetProperty("posterPath").GetString().ShouldBe("/abc123.jpg");
        items[0].GetProperty("reason").GetString().ShouldBe("Recommended for Alien and Heat");
        var seeds = items[0].GetProperty("seeds");
        seeds.EnumerateArray().Select(seed => seed.GetProperty("key").GetString()).ShouldBe(["movie:7", "tmdb:9"]);
        seeds[0].EnumerateObject().Select(property => property.Name).ShouldBe(["key", "title"], ignoreOrder: true);
        items[1].GetProperty("releaseYear").ValueKind.ShouldBe(JsonValueKind.Null);
        items[1].GetProperty("posterPath").ValueKind.ShouldBe(JsonValueKind.Null);
        items[1].GetProperty("seeds").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task GetNotInLibrary_FilteredShortRow_PreservesStatusOrderAndCardFieldSet()
    {
        // arrange
        OutsideHandlerReturns(
            Card(945971, "Next Eligible Survivor", 1997, null, "Recommended for Alien and Heat"),
            Card(945972, "Collection Representative", 1998, null, "Recommended for Alien and Heat"));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(Route, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("page").GetInt32().ShouldBe(1);
        var items = body.GetProperty("items");
        items.GetArrayLength().ShouldBe(2);
        items.EnumerateArray().Select(card => card.GetProperty("tmdbId").GetInt32()).ShouldBe([945971, 945972]);
        foreach (var card in items.EnumerateArray())
        {
            card.EnumerateObject().Select(property => property.Name).ShouldBe(
                ["tmdbId", "title", "releaseYear", "posterPath", "reason", "seeds"],
                ignoreOrder: true);
            card.GetProperty("posterPath").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task GetNotInLibrary_OmittedParameters_UsesPageOnePageSizeTwentyAndMatchSort()
    {
        // arrange
        OutsideHandlerReturns();
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(Route, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await handler.Received(1).HandleAsync(
            Arg.Is<GetOutsideLibraryRecommendationsQuery>(query =>
                query.Page == 1
                && query.PageSize == 20
                && query.Sort == OutsideLibrarySort.Match
                && query.Seeds.Count == 0
                && query.Decades.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_ExplicitParameters_ArePassedToTheHandlerAsTypedValues()
    {
        // arrange
        OutsideHandlerReturns(Card(201, "Second", 2002, null, "Recommended for Seed 1"));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{Route}?page=2&pageSize=5&sort=year&seed=tmdb%3A9&decade=2000",
            cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("page").GetInt32().ShouldBe(1);
        await handler.Received(1).HandleAsync(
            Arg.Is<GetOutsideLibraryRecommendationsQuery>(query =>
                query.Page == 2
                && query.PageSize == 5
                && query.Sort == OutsideLibrarySort.Year
                && query.Seeds.SequenceEqual(new[] { "tmdb:9" })
                && query.Decades.SequenceEqual(new[] { 2000 })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_OnlyBatchParameter_IsIgnoredAndServedAsPageOne()
    {
        // arrange
        OutsideHandlerReturns(Card(101, "First", 2001, null, "Recommended for Seed 1"));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?batch=2", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("page").GetInt32().ShouldBe(1);
        body.GetProperty("items").EnumerateArray()
            .Select(card => card.GetProperty("tmdbId").GetInt32()).ShouldBe([101]);
        body.GetRawText().ShouldNotContain("batch");
        await handler.Received(1).HandleAsync(
            Arg.Is<GetOutsideLibraryRecommendationsQuery>(query => query.Page == 1 && query.PageSize == 20),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_MaximumPageSize_IsAccepted()
    {
        // arrange
        OutsideHandlerReturns();
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?pageSize=100", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await handler.Received(1).HandleAsync(
            Arg.Is<GetOutsideLibraryRecommendationsQuery>(query => query.PageSize == 100),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_ExtremePastEndPage_IsAcceptedWithoutOverflow()
    {
        // arrange
        OutsideHandlerReturns(new OutsideLibraryPageResult(
            [],
            Page: int.MaxValue,
            PageSize: 20,
            TotalCount: 42,
            Facets: new OutsideLibraryPageFacets([], [new OutsideLibraryDecadeFacet(1990, 42)])));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?page={int.MaxValue}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("page").GetInt32().ShouldBe(int.MaxValue);
        body.GetProperty("totalCount").GetInt32().ShouldBe(42);
        body.GetProperty("items").GetArrayLength().ShouldBe(0);
        body.GetProperty("facets").GetProperty("decades")[0].GetProperty("count").GetInt32().ShouldBe(42);
        await handler.Received(1).HandleAsync(
            Arg.Is<GetOutsideLibraryRecommendationsQuery>(query => query.Page == int.MaxValue),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_WellFormedFiltersMatchingNothing_Returns200WithEmptyItemsAndRealFacets()
    {
        // arrange
        OutsideHandlerReturns(new OutsideLibraryPageResult(
            [],
            Page: 1,
            PageSize: 20,
            TotalCount: 0,
            Facets: new OutsideLibraryPageFacets(
                [new OutsideLibrarySeedFacet("movie:9", "Seed Nine", 2)],
                [new OutsideLibraryDecadeFacet(1990, 1)])));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?seed=movie%3A9&decade=1990", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("items").GetArrayLength().ShouldBe(0);
        body.GetProperty("totalCount").GetInt32().ShouldBe(0);
        body.GetProperty("facets").GetProperty("seeds")[0].GetProperty("key").GetString().ShouldBe("movie:9");
        body.GetProperty("facets").GetProperty("decades")[0].GetProperty("decade").GetInt32().ShouldBe(1990);
    }

    [Theory]
    [InlineData(false, "configured-key")]
    [InlineData(true, "  ")]
    public async Task GetNotInLibrary_TmdbUnconfigured_ReturnsOkEmptyPagedEnvelopeWithoutDispatching(bool enabled, string apiKey)
    {
        // arrange
        OutsideHandlerReturns(Card(101, "Array", 1979, null, "Recommended for Alien and Heat"));
        await using var host = CreateHost(tmdbEnabled: enabled, apiKey: apiKey);
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}?page=3&pageSize=5&sort=title", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["items", "page", "pageSize", "totalCount", "facets"], ignoreOrder: true);
        body.GetProperty("page").GetInt32().ShouldBe(3);
        body.GetProperty("pageSize").GetInt32().ShouldBe(5);
        body.GetProperty("totalCount").GetInt32().ShouldBe(0);
        body.GetProperty("items").GetArrayLength().ShouldBe(0);
        body.GetProperty("facets").GetProperty("seeds").GetArrayLength().ShouldBe(0);
        body.GetProperty("facets").GetProperty("decades").GetArrayLength().ShouldBe(0);
        await handler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_ConfiguredWithoutCandidates_ReturnsOkEmptyEnvelope()
    {
        // arrange
        OutsideHandlerReturns();
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(Route, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("page").GetInt32().ShouldBe(1);
        body.GetProperty("totalCount").GetInt32().ShouldBe(0);
        body.GetProperty("items").GetArrayLength().ShouldBe(0);
        await handler.Received(1)
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task GetNotInLibrary_InvalidKnownParameter_Returns400ProblemBeforeDispatch(string query)
    {
        // arrange
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}{query}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        body.GetProperty("status").GetInt32().ShouldBe(400);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetRawText().ShouldNotContain("configured-key");
        body.GetRawText().ShouldNotContain("BadHttpRequestException");
        body.GetRawText().ShouldNotContain("must be a single");
        await handler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(InvalidRequestsWhileTmdbDisabled))]
    public async Task GetNotInLibrary_InvalidKnownParameterWhileTmdbDisabled_StillReturns400(string query)
    {
        // arrange
        await using var host = CreateHost(tmdbEnabled: false, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{Route}{query}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        body.GetProperty("status").GetInt32().ShouldBe(400);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        await handler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_SortTitle_OrdersCaseInsensitivelyThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?sort=title", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([102, 104, 103, 101]);
    }

    [Fact]
    public async Task GetNotInLibrary_SortYear_NewestFirstWithUnknownYearsLastThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?sort=year", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([102, 101, 104, 103]);
    }

    [Fact]
    public async Task GetNotInLibrary_SortMatchAndOmitted_KeepsMatchRankOrderThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var omitted = await GetJsonAsync(client, Route, cancellationToken);
        var explicitMatch = await GetJsonAsync(client, $"{Route}?sort=match", cancellationToken);

        // assert
        ItemIds(omitted).ShouldBe([101, 102, 103, 104]);
        ItemIds(explicitMatch).ShouldBe([101, 102, 103, 104]);
        omitted.GetProperty("page").GetInt32().ShouldBe(1);
        omitted.GetProperty("pageSize").GetInt32().ShouldBe(20);
    }

    [Fact]
    public async Task GetNotInLibrary_SeedMovieFilter_SelectsMovieSeededCardsWithCrossFilteredDecades()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?seed=movie%3A1", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101, 104]);
        body.GetProperty("totalCount").GetInt32().ShouldBe(2);
        body.GetProperty("facets").GetProperty("decades").EnumerateArray()
            .Select(facet => (facet.GetProperty("decade").GetInt32(), facet.GetProperty("count").GetInt32()))
            .ShouldBe([(1990, 2)]);
        body.GetProperty("facets").GetProperty("seeds").EnumerateArray()
            .Select(facet => (facet.GetProperty("key").GetString(), facet.GetProperty("count").GetInt32()))
            .ShouldBe([("movie:1", 2), ("tmdb:9", 2), ("movie:2", 1)]);
    }

    [Fact]
    public async Task GetNotInLibrary_SeedTmdbFilter_SelectsTmdbSeededCardsThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?seed=tmdb%3A9", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101, 103]);
        body.GetProperty("facets").GetProperty("decades").EnumerateArray()
            .Select(facet => (facet.GetProperty("decade").GetInt32(), facet.GetProperty("count").GetInt32()))
            .ShouldBe([(1990, 1)]);
    }

    [Fact]
    public async Task GetNotInLibrary_DecadeFilter_SelectsThatDecadeWithCrossFilteredSeeds()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?decade=1990", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101, 104]);
        body.GetProperty("facets").GetProperty("seeds").EnumerateArray()
            .Select(facet => (facet.GetProperty("key").GetString(), facet.GetProperty("count").GetInt32()))
            .ShouldBe([("movie:1", 2), ("tmdb:9", 1)]);
    }

    [Fact]
    public async Task GetNotInLibrary_CombinedSeedAndDecade_AppliesBothFiltersConjunctively()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?seed=tmdb%3A9&decade=1990", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101]);
        body.GetProperty("totalCount").GetInt32().ShouldBe(1);
        body.GetProperty("facets").GetProperty("seeds").EnumerateArray()
            .Select(facet => (facet.GetProperty("key").GetString(), facet.GetProperty("count").GetInt32()))
            .ShouldBe([("movie:1", 2), ("tmdb:9", 1)]);
        body.GetProperty("facets").GetProperty("decades").EnumerateArray()
            .Select(facet => facet.GetProperty("decade").GetInt32()).ShouldBe([1990]);
    }

    [Fact]
    public async Task GetNotInLibrary_RepeatedSeeds_MatchesAnySeedThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&seed=movie%3A2", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101, 102, 104]);
        body.GetProperty("totalCount").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task GetNotInLibrary_RepeatedDecades_MatchesAnyDecadeThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var body = await GetJsonAsync(client, $"{Route}?decade=1990&decade=2020", cancellationToken);

        // assert
        ItemIds(body).ShouldBe([101, 102, 104]);
        body.GetProperty("totalCount").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task GetNotInLibrary_RepeatedSeedsAndDecades_MatchesAnyWithinGroupAndBothGroupsThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var bothGroups = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&seed=movie%3A2&decade=1990&decade=2020", cancellationToken);
        var seedOnlyGroup = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&decade=1990&decade=2020", cancellationToken);
        var decadeOnlyGroup = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&seed=movie%3A2&decade=1990", cancellationToken);

        // assert
        ItemIds(bothGroups).ShouldBe([101, 102, 104]);
        ItemIds(seedOnlyGroup).ShouldBe([101, 104]);
        ItemIds(decadeOnlyGroup).ShouldBe([101, 104]);
    }

    [Fact]
    public async Task GetNotInLibrary_RepeatedFilters_PaginatesFilteredResultsThroughTheRealHandler()
    {
        // arrange
        await using var host = CreateRealHost(RealSource());
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var pageOne = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&seed=movie%3A2&page=1&pageSize=2", cancellationToken);
        var pageTwo = await GetJsonAsync(client, $"{Route}?seed=movie%3A1&seed=movie%3A2&page=2&pageSize=2", cancellationToken);

        // assert
        ItemIds(pageOne).ShouldBe([101, 102]);
        pageOne.GetProperty("totalCount").GetInt32().ShouldBe(3);
        ItemIds(pageTwo).ShouldBe([104]);
        pageTwo.GetProperty("totalCount").GetInt32().ShouldBe(3);
        pageTwo.GetProperty("page").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task GetNotInLibrary_WarmPageTwo_PerformsNoAdapterBuildThroughTheEndpoint()
    {
        // arrange
        var source = RealSource();
        await using var host = CreateRealHost(source);
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        var pageOne = await GetJsonAsync(client, $"{Route}?page=1&pageSize=2", cancellationToken);
        ItemIds(pageOne).ShouldBe([101, 102]);
        source.BuildCount.ShouldBe(1);

        // act: a fresh build would now return a different list; the warm visit must not build
        source.CurrentAdmitted = [Card(999, "Late Arrival", 2024, null, "Recommended for Seed One")];
        var pageTwo = await GetJsonAsync(client, $"{Route}?page=2&pageSize=2", cancellationToken);

        // assert
        source.BuildCount.ShouldBe(1);
        ItemIds(pageTwo).ShouldBe([103, 104]);
        pageTwo.GetProperty("totalCount").GetInt32().ShouldBe(4);
        pageTwo.GetProperty("facets").GetProperty("seeds").EnumerateArray()
            .Select(facet => facet.GetProperty("key").GetString())
            .ShouldBe(pageOne.GetProperty("facets").GetProperty("seeds").EnumerateArray()
                .Select(facet => facet.GetProperty("key").GetString()));
    }

    [Fact]
    public async Task GetNotInLibrary_ChallengesUnauthenticatedBeforeAnyEmptyOrHandlerBranch()
    {
        // arrange
        OutsideHandlerReturns(Card(101, "Array", 1979, null, "Recommended for Alien and Heat"));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key", enforceAuthentication: true);
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(Route, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await handler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetNotInLibrary_MakesNoHttpRequests()
    {
        // arrange
        var requests = new RequestRecorder();
        OutsideHandlerReturns(Card(101, "Array", 1979, null, "Recommended for Alien and Heat"));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key", requests: requests);
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(Route, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        requests.Uris.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetNotInLibrary_LeavesForYouIdsAndOrderUnchanged()
    {
        // arrange
        OutsideHandlerReturns(Card(101, "Array", 1979, null, "Recommended for Alien and Heat"));
        var first = Recommended(
            new MovieSummary(
                new MovieId(51),
                "First",
                null,
                null,
                null,
                null,
                EnrichmentStatus.Enriched,
                false,
                false,
                Review.None),
            4.5);
        var second = Recommended(
            new MovieSummary(
                new MovieId(52),
                "Second",
                null,
                null,
                null,
                null,
                EnrichmentStatus.Enriched,
                false,
                false,
                Review.None),
            -1.25);
        forYouHandler.HandleAsync(Arg.Any<GetForYouRecommendationsQuery>(), Arg.Any<CancellationToken>())
            .Returns(new ForYouRecommendationsPage([first, second], false, true));
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        await client.GetAsync(Route, cancellationToken);
        var response = await client.GetAsync(ForYouRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ShouldBe([51, 52]);
        body.GetRawText().ShouldNotContain("tmdbId");
        body.GetRawText().ShouldNotContain("not-in-library");
    }

    [Fact]
    public async Task GetNotInLibrary_LeavesRelatedLibraryOnlyAndCrowdConsumersIsolated()
    {
        // arrange
        OutsideHandlerReturns(Card(101, "Array", 1979, null, "Recommended for Alien and Heat"));
        var seed = Movie.Create(
            new MovieId(7),
            "Related seed",
            new LibraryPath("C:/library/related-seed.mkv"),
            new MediaFormat("mkv"));
        seed.MarkEnriched(new MovieMetadata(seed.Title), DateTimeOffset.UnixEpoch);
        movies.GetAsync(new MovieId(7), Arg.Any<CancellationToken>()).Returns(seed);
        relatedHandler.HandleAsync(Arg.Any<GetRecommendationsQuery>(), Arg.Any<CancellationToken>())
            .Returns(ImmutableList<RecommendedMovie>.Empty);
        await using var host = CreateHost(tmdbEnabled: true, apiKey: "configured-key");
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(RelatedRoute, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await handler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>());
        await forYouHandler.DidNotReceiveWithAnyArgs()
            .HandleAsync(Arg.Any<GetForYouRecommendationsQuery>(), Arg.Any<CancellationToken>());
        await relatedHandler.Received(1)
            .HandleAsync(Arg.Any<GetRecommendationsQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Routes_BothRecommendationReads_ShareTheSameAuthorizationConvention()
    {
        // arrange
        using var host = new ApiHostFactory();
        var endpoints = host.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .ToArray();

        // act
        var discovery = endpoints.First(endpoint => RouteOf(endpoint) == Route);
        var forYou = endpoints.First(endpoint => RouteOf(endpoint) == ForYouRoute);

        // assert
        AuthorizeMetadata(discovery).ShouldBe(AuthorizeMetadata(forYou));
        AllowAnonymousMetadata(discovery).ShouldBe(AllowAnonymousMetadata(forYou));
    }

    private void OutsideHandlerReturns(params OutsideLibraryRecommendation[] cards) =>
        OutsideHandlerReturns(new OutsideLibraryPageResult(
            cards,
            Page: 1,
            PageSize: 20,
            TotalCount: cards.Length,
            Facets: new OutsideLibraryPageFacets([], [])));

    private void OutsideHandlerReturns(OutsideLibraryPageResult page) =>
        handler.HandleAsync(Arg.Any<GetOutsideLibraryRecommendationsQuery>(), Arg.Any<CancellationToken>())
            .Returns(new GetOutsideLibraryRecommendationsResult(page));

    private WebApplicationFactory<Program> CreateHost(
        bool tmdbEnabled,
        string apiKey,
        bool enforceAuthentication = false,
        RequestRecorder? requests = null) =>
        CreateHostCore(tmdbEnabled, apiKey, enforceAuthentication, requests, realHandler: null);

    private WebApplicationFactory<Program> CreateRealHost(FakeCandidateSource source)
    {
        var realHandler = new GetOutsideLibraryRecommendationsQueryHandler(
            source,
            new OutsideLibraryVisitSnapshotStore(TimeProvider.System, TimeSpan.FromMinutes(15)),
            Options.Create(new RecommendationOptions()),
            Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>());
        return CreateHostCore(
            tmdbEnabled: true,
            apiKey: "configured-key",
            enforceAuthentication: false,
            requests: null,
            realHandler: realHandler);
    }

    private WebApplicationFactory<Program> CreateHostCore(
        bool tmdbEnabled,
        string apiKey,
        bool enforceAuthentication,
        RequestRecorder? requests,
        IQueryHandler<GetOutsideLibraryRecommendationsQuery, GetOutsideLibraryRecommendationsResult>? realHandler) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = tmdbEnabled.ToString(),
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = apiKey,
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "https://example.invalid/",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(movies));
                services.Replace(realHandler is null
                    ? ServiceDescriptor.Singleton(handler)
                    : ServiceDescriptor.Singleton(realHandler));
                services.Replace(ServiceDescriptor.Singleton(forYouHandler));
                services.Replace(ServiceDescriptor.Singleton(relatedHandler));
                if (enforceAuthentication)
                {
                    services.AddAuthentication("Rejecting")
                        .AddScheme<AuthenticationSchemeOptions, RejectingAuthenticationHandler>("Rejecting", null);
                    services.AddAuthorization(options => options.FallbackPolicy = new AuthorizationPolicyBuilder("Rejecting")
                        .RequireAuthenticatedUser()
                        .Build());
                }

                if (requests is not null)
                {
                    services.ConfigureHttpClientDefaults(client =>
                        client.AddHttpMessageHandler(() => new RecordingHandler(requests)));
                }
            });
        });

    private static async Task<JsonElement> GetJsonAsync(
        HttpClient client,
        string url,
        CancellationToken cancellationToken)
    {
        var response = await client.GetAsync(url, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    private static int[] ItemIds(JsonElement body) =>
        [.. body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("tmdbId").GetInt32())];

    private static FakeCandidateSource RealSource() =>
        new()
        {
            CurrentAdmitted =
            [
                Card(101, "Zebra", 1999, null, "Recommended for Seed One",
                    new OutsideLibrarySeed("movie:1", "Seed One"), new OutsideLibrarySeed("tmdb:9", "Marked Title")),
                Card(102, "alpha", 2024, null, "Recommended for Seed Two",
                    new OutsideLibrarySeed("movie:2", "Seed Two")),
                Card(103, "Middle", null, null, "Recommended for Marked Title",
                    new OutsideLibrarySeed("tmdb:9", "Marked Title")),
                Card(104, "Beta", 1990, null, "Recommended for Seed One",
                    new OutsideLibrarySeed("movie:1", "Seed One")),
            ],
        };

    private static OutsideLibraryRecommendation Card(
        int tmdbId,
        string title,
        int? releaseYear,
        string? posterPath,
        string reason,
        params OutsideLibrarySeed[] seeds) =>
        new(tmdbId, title, releaseYear, posterPath, reason, seeds);

    private static RecommendedMovie Recommended(MovieSummary summary, double score) =>
        new(summary, score, [new RecommendationEvidence("Director", "Same director", ["Ridley Scott"])]);

    private static string RouteOf(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText ?? string.Empty;

    private static string[] AuthorizeMetadata(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        [.. endpoint.Metadata
            .GetOrderedMetadata<IAuthorizeData>()
            .Select(data => $"{data.Policy}|{data.Roles}|{data.AuthenticationSchemes}")];

    private static bool AllowAnonymousMetadata(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    private sealed class FakeCandidateSource : IRecommendationCandidateSource
    {
        public IReadOnlyList<OutsideLibraryRecommendation> CurrentAdmitted { get; set; } = [];

        public int BuildCount { get; private set; }

        public Task<OutsideLibraryRecommendationSnapshot> GetOutsideLibraryRecommendationsAsync(
            CancellationToken ct)
        {
            BuildCount++;
            return Task.FromResult(new OutsideLibraryRecommendationSnapshot([], [], CurrentAdmitted));
        }

        public Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
            MovieId selectedMovieId,
            int? collectionId,
            CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<RecommendationLibrarySnapshot> GetLibraryFeaturesAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RecommendationLibraryEntryIdentities>> GetLibraryEntityIdentitiesAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RecordOutsideLibraryChoiceAsync(int tmdbId, OutsideLibraryChoice choice, CancellationToken ct) =>
            Task.CompletedTask;

        public Task RemoveOutsideLibraryChoiceAsync(int tmdbId, CancellationToken ct) =>
            Task.CompletedTask;
    }

    private sealed class RequestRecorder
    {
        internal List<Uri?> Uris { get; } = [];
    }

    private sealed class RecordingHandler(RequestRecorder recorder) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            recorder.Uris.Add(request.RequestUri);
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class RejectingAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.NoResult());
    }
}
