using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using FsCheck;
using FsCheck.Fluent;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Library;
using LamuFlix.Core.Library;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Library;
using LamuFlix.UnitTests.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Xunit;
using SortDirection = LamuFlix.Core.Library.SortDirection;

namespace LamuFlix.IntegrationTests;

public sealed class LibraryEndpointsTests(ApiHostFactory factory) : IClassFixture<ApiHostFactory>
{
    private const string BrowseRoute = "/api/movies";
    private const string ProblemDetailsJson = "application/problem+json";
    private const string RequiredQuery = "sort=Title&direction=Ascending&page=1&pageSize=20";
    private const string BrowseResponseType = "LamuFlix.Api.Endpoints.BrowseMoviesResponse";
    private const string DetailsResponseType = "LamuFlix.Api.Endpoints.MovieDetailsResponse";
    private const string TrailerKey = "dQw4w9WgXcQ";

    private static readonly DateTimeOffset Clock = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly RecordingMovieCatalog catalog = new();

    private readonly RecordingDeleteHandler deleteHandler = new();

    [Fact]
    public void Validators_StartedComposition_ResolveForBothHandlerQueries()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var browse = scope.ServiceProvider.GetServices<IValidator<BrowseMoviesQuery>>().ToList();
        var details = scope.ServiceProvider.GetServices<IValidator<GetMovieDetailsQuery>>().ToList();

        // assert
        browse.ShouldHaveSingleItem().ShouldBeOfType<BrowseMoviesQueryValidator>();
        details.ShouldHaveSingleItem().ShouldBeOfType<GetMovieDetailsQueryValidator>();
    }

    [Fact]
    public async Task BrowseMovies_CodecQuery_DispatchesTheDecodedQueryAndReturnsThePage()
    {
        // arrange
        var query = Accepted();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{MovieQueryString.Format(query)}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        body.GetProperty("totalCount").GetInt32().ShouldBe(1);
        body.GetProperty("items")[0].GetProperty("title").GetString().ShouldBe("Heat");
        catalog.Queries.ShouldHaveSingleItem().ShouldBe(query);
    }

    [Fact]
    [Trait("Category", "Property")]
    public void BrowseMovies_GeneratedQuery_RoundTripsToAnEqualDispatchedQuery()
    {
        // arrange
        using var catalogFactory = WithCatalog();
        var cancellationToken = TestContext.Current.CancellationToken;

        // assert
        AssertRoundTrips(catalogFactory, catalog, cancellationToken);
    }

    private static void AssertRoundTrips(
        WebApplicationFactory<Program> catalogFactory,
        RecordingMovieCatalog catalog,
        CancellationToken cancellationToken)
    {
        var property = Prop.ForAll(MovieQueryFixture.Queries(), query =>
        {
            using var client = catalogFactory.CreateClient();
            catalog.Queries.Clear();
            var response = client.GetAsync($"{BrowseRoute}?{MovieQueryString.Format(query)}", cancellationToken)
                .GetAwaiter()
                .GetResult();

            return response.IsSuccessStatusCode && catalog.Queries.Single().Equals(query);
        });

        property.QuickCheckThrowOnFailure();
    }

    [Theory]
    [InlineData("text=&", "")]
    [InlineData("", null)]
    public async Task BrowseMovies_TextKey_PreservesEmptyVersusAbsent(string prefix, string? expected)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?{prefix}{RequiredQuery}",
            cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        catalog.Queries.ShouldHaveSingleItem().Text.ShouldBe(expected);
    }

    [Fact]
    public async Task BrowseMovies_RepeatedArrayKeys_PreserveRequestOrder()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?genreIds=3&genreIds=1&genreIds=2&statuses=Failed&statuses=Pending&{RequiredQuery}",
            cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dispatched = catalog.Queries.ShouldHaveSingleItem();
        dispatched.GenreIds.ShouldBe([3, 1, 2]);
        dispatched.Statuses.ShouldBe([EnrichmentStatus.Failed, EnrichmentStatus.Pending]);
    }

    [Fact]
    public async Task BrowseMovies_EmptyBounds_StayDistinctFromAbsentBounds()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?runtimeMin=&runtimeMax=&runtimeIncludeUnknown=false&yearMin=&yearMax=&{RequiredQuery}",
            cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dispatched = catalog.Queries.ShouldHaveSingleItem();
        dispatched.Runtime.ShouldBe(new RuntimeRange(null, null, false));
        dispatched.Year.ShouldBe(new YearRange(null, null));
    }

    [Fact]
    public async Task BrowseMovies_AbsentBounds_StayNull()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dispatched = catalog.Queries.ShouldHaveSingleItem();
        dispatched.Runtime.ShouldBeNull();
        dispatched.Year.ShouldBeNull();
        dispatched.Rating.ShouldBeNull();
        dispatched.InWatchlist.ShouldBeNull();
    }

    [Fact]
    public async Task BrowseMovies_FolderCollection_DispatchesTheFilter()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?folderCollection=007%20James%20Bond%20Collection&{RequiredQuery}", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        catalog.Queries.ShouldHaveSingleItem().FolderCollection.ShouldBe("007 James Bond Collection");
    }

    [Fact]
    public async Task BrowseMovies_AbsentFolderCollection_LeavesFolderCollectionNull()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        catalog.Queries.ShouldHaveSingleItem().FolderCollection.ShouldBeNull();
    }

    [Theory]
    [InlineData("folderCollection=", "folderCollection")]
    [InlineData("folderCollection=%20%20", "folderCollection")]
    [InlineData("folderCollection=Bond%2FCollection", "folderCollection")]
    [InlineData("folderCollection=One&folderCollection=Two", "folderCollection")]
    public async Task BrowseMovies_InvalidFolderCollection_FailsFieldKeyedWithoutReachingTheCatalog(
        string folder,
        string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{folder}&{RequiredQuery}", cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task BrowseMovies_DirectorId_DispatchesTheSingularDirectorFilter()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?directorId=7&{RequiredQuery}", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        catalog.Queries.ShouldHaveSingleItem().DirectorId.ShouldBe(7);
    }

    [Theory]
    [InlineData("")]
    [InlineData("directorId=")]
    public async Task BrowseMovies_AbsentOrEmptyDirectorId_LeavesTheDirectorNull(string directorQuery)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            directorQuery.Length == 0
                ? $"{BrowseRoute}?{RequiredQuery}"
                : $"{BrowseRoute}?{directorQuery}&{RequiredQuery}",
            cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        catalog.Queries.ShouldHaveSingleItem().DirectorId.ShouldBeNull();
    }

    [Theory]
    [InlineData("directorId=1&directorId=2", "directorId")]
    [InlineData("directorId=nope", "directorId")]
    [InlineData("directorId=2147483648", "directorId")]
    public async Task BrowseMovies_InvalidDirectorId_FailsFieldKeyedWithoutReachingTheCatalog(
        string directorQuery,
        string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?{directorQuery}&{RequiredQuery}",
            cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("page=1&page=2&sort=Title&direction=Ascending&pageSize=20", "page")]
    [InlineData("sort=title&direction=Ascending&page=1&pageSize=20", "sort")]
    [InlineData("sort=Title&direction=ascending&page=1&pageSize=20", "direction")]
    [InlineData("statuses=pending&sort=Title&direction=Ascending&page=1&pageSize=20", "statuses")]
    [InlineData("page=nope&sort=Title&direction=Ascending&pageSize=20", "page")]
    [InlineData("pageSize=1.5&sort=Title&direction=Ascending&page=1", "pageSize")]
    [InlineData("genreIds=x&sort=Title&direction=Ascending&page=1&pageSize=20", "genreIds")]
    [InlineData("inWatchlist=yes&sort=Title&direction=Ascending&page=1&pageSize=20", "inWatchlist")]
    [InlineData("sort=Title&sort=Year&direction=Ascending&page=1&pageSize=20", "sort")]
    [InlineData("inWatchlist=true&inWatchlist=false&sort=Title&direction=Ascending&page=1&pageSize=20", "inWatchlist")]
    [InlineData("runtimeIncludeUnknown=&sort=Title&direction=Ascending&page=1&pageSize=20", "runtimeIncludeUnknown")]
    public async Task BrowseMovies_MalformedValues_FailFieldKeyedWithoutReachingTheCatalog(
        string rawQuery,
        string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{rawQuery}", cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("runtimeMin=1&sort=Title&direction=Ascending&page=1&pageSize=20", "runtimeMax")]
    [InlineData("runtimeMin=1&sort=Title&direction=Ascending&page=1&pageSize=20", "runtimeIncludeUnknown")]
    [InlineData("runtimeMax=2&sort=Title&direction=Ascending&page=1&pageSize=20", "runtimeMin")]
    [InlineData("yearMin=1990&sort=Title&direction=Ascending&page=1&pageSize=20", "yearMax")]
    [InlineData("minRating=7&sort=Title&direction=Ascending&page=1&pageSize=20", "maxRating")]
    [InlineData("maxRating=8.5&sort=Title&direction=Ascending&page=1&pageSize=20", "minRating")]
    public async Task BrowseMovies_PartialRange_FailsFieldKeyedOnTheMissingMembers(
        string rawQuery,
        string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{rawQuery}", cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task BrowseMovies_MissingRequiredKeys_ReportsFourFieldFailuresWithoutReachingTheCatalog()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(BrowseRoute, cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        Fields(problem).ShouldBe(
            ["Query.Direction", "Query.Page.Number", "Query.Page.Size", "Query.Sort"],
            ignoreOrder: true);
        catalog.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task BrowseMovies_PageSizeAboveTheLimit_IsRejectedByTheDecoratedValidator()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?sort=Title&direction=Ascending&page=1&pageSize=101",
            cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, "Query.Page.Size");
        catalog.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("yearMin=2000&yearMax=1990", "Query.Year")]
    [InlineData("runtimeMin=20&runtimeMax=10&runtimeIncludeUnknown=false", "Query.Runtime")]
    [InlineData("minRating=8&maxRating=7", "Query.Rating")]
    public async Task BrowseMovies_InvertedBounds_ReachTheDecoratedValidator(string range, string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(
            $"{BrowseRoute}?{range}&{RequiredQuery}",
            cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("minRating=7&maxRating=", 7.0, null)]
    [InlineData("minRating=&maxRating=8.5", null, 8.5)]
    [InlineData("minRating=0&maxRating=10", 0.0, 10.0)]
    [InlineData("minRating=07.0&maxRating=7.1", 7.0, 7.1)]
    [InlineData("minRating=&maxRating=", null, null)]
    [InlineData("minRating=7&maxRating=7.0", 7.0, 7.0)]
    public async Task BrowseMovies_PairedRatingKeys_DispatchTheCanonicalRange(
        string range,
        double? min,
        double? max)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{range}&{RequiredQuery}", cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dispatched = catalog.Queries.ShouldHaveSingleItem();
        dispatched.Rating.ShouldBe(new RatingRange((decimal?)min, (decimal?)max));
    }

    [Theory]
    [InlineData("minRating=%2B7&maxRating=", "minRating")]
    [InlineData("minRating=-0&maxRating=", "minRating")]
    [InlineData("minRating=1e1&maxRating=", "minRating")]
    [InlineData("minRating=%207&maxRating=", "minRating")]
    [InlineData("minRating=7%20&maxRating=", "minRating")]
    [InlineData("minRating=7,0&maxRating=", "minRating")]
    [InlineData("minRating=7.&maxRating=", "minRating")]
    [InlineData("minRating=.5&maxRating=", "minRating")]
    [InlineData("minRating=7.00&maxRating=", "minRating")]
    [InlineData("minRating=7.10&maxRating=", "minRating")]
    [InlineData("minRating=NaN&maxRating=", "minRating")]
    [InlineData("minRating=10.1&maxRating=", "minRating")]
    [InlineData("minRating=11&maxRating=", "minRating")]
    [InlineData("minRating=7.5.5&maxRating=", "minRating")]
    [InlineData("minRating=7&minRating=8&maxRating=", "minRating")]
    public async Task BrowseMovies_InvalidRatingText_FailsFieldKeyedWithoutReachingTheCatalog(
        string range,
        string field)
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{range}&{RequiredQuery}", cancellationToken);
        var problem = await ReadProblemAsync(response, cancellationToken);

        // assert
        ShouldFailField(problem, field);
        catalog.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task BrowseMovies_ValidationFailure_EmitsProblemDetailsCarryingTheFieldErrors()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(BrowseRoute, cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe((int)HttpStatusCode.UnprocessableEntity);
        problem.Title.ShouldNotBeNullOrWhiteSpace();
        problem.Extensions.ShouldContainKey("errors");
        ErrorFields(problem.Extensions["errors"]).ShouldBe(
            ["Query.Direction", "Query.Page.Number", "Query.Page.Size", "Query.Sort"],
            ignoreOrder: true);
        catalog.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetMovieDetails_KnownId_DispatchesTheParsedMovieIdAndReturnsTheDetails()
    {
        // arrange
        catalog.Details = KnownDetails();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        body.GetProperty("title").GetString().ShouldBe("Heat");
        catalog.DetailsIds.ShouldHaveSingleItem().ShouldBe(new MovieId(7));
    }

    [Fact]
    public async Task BrowseMovies_SuccessBody_MatchesTheFrozenScalarShape()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        ShouldCarryExactly(body, "items", "totalCount");
        var item = body.GetProperty("items").EnumerateArray().ToList().ShouldHaveSingleItem();
        ShouldCarryExactly(item, SummaryPropertyNames);
        item.GetProperty("failureCategory").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("failureMessage").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Number);
        item.GetProperty("id").GetInt32().ShouldBe(1);
        item.GetProperty("title").ValueKind.ShouldBe(JsonValueKind.String);
        item.GetProperty("title").GetString().ShouldBe("Heat");
        item.GetProperty("posterUrl").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("isInWatchlist").ValueKind.ShouldBe(JsonValueKind.True);
        body.GetProperty("totalCount").ValueKind.ShouldBe(JsonValueKind.Number);
        body.GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task BrowseMovies_FailedWithKnownCategory_SerializesTheCallerSafeFailureProjection()
    {
        // arrange
        catalog.Summaries = [FailedSummary(EnrichmentFailureCategory.DuplicateImdbId)];
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var item = body.GetProperty("items").EnumerateArray().ToList().ShouldHaveSingleItem();
        ShouldCarryExactly(item, SummaryPropertyNames);
        item.GetProperty("enrichmentStatus").GetString().ShouldBe("Failed");
        item.GetProperty("failureCategory").ValueKind.ShouldBe(JsonValueKind.String);
        item.GetProperty("failureCategory").GetString().ShouldBe("duplicate_imdb_id");
        item.GetProperty("failureMessage").ValueKind.ShouldBe(JsonValueKind.String);
        item.GetProperty("failureMessage").GetString()
            .ShouldBe(EnrichmentFailureCategory.DuplicateImdbId.SafeDescription);
    }

    [Fact]
    public async Task GetMovieDetails_FailedWithKnownCategory_SerializesTheCallerSafeFailureProjection()
    {
        // arrange
        catalog.Details = FailedDetails(EnrichmentFailureCategory.DuplicateImdbId);
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ShouldCarryExactly(body, DetailsPropertyNames);
        body.GetProperty("enrichmentStatus").GetString().ShouldBe("Failed");
        body.GetProperty("failureCategory").GetString().ShouldBe("duplicate_imdb_id");
        body.GetProperty("failureMessage").GetString()
            .ShouldBe(EnrichmentFailureCategory.DuplicateImdbId.SafeDescription);
    }

    [Fact]
    public async Task BrowseMovies_FailedWithoutCategory_SerializesBothFailureFieldsAsJsonNull()
    {
        // arrange
        catalog.Summaries = [FailedSummary(category: null)];
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var item = body.GetProperty("items").EnumerateArray().ToList().ShouldHaveSingleItem();
        item.GetProperty("enrichmentStatus").GetString().ShouldBe("Failed");
        ShouldCarryJsonNull(item, "failureCategory", "failureMessage");
    }

    [Fact]
    public async Task GetMovieDetails_FailedWithoutCategory_SerializesBothFailureFieldsAsJsonNull()
    {
        // arrange
        catalog.Details = FailedDetails(category: null);
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("enrichmentStatus").GetString().ShouldBe("Failed");
        ShouldCarryJsonNull(body, "failureCategory", "failureMessage");
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Enriched")]
    [InlineData("NotFound")]
    public async Task LibraryResponses_NonFailedStatus_SerializesBothFailureFieldsAsJsonNull(string status)
    {
        // arrange
        var enrichmentStatus = EnrichmentStatus.FromName(status, ignoreCase: false);
        catalog.Summaries = [SummaryWith(enrichmentStatus, EnrichmentFailureCategory.RateLimited)];
        catalog.Details = DetailsWith(enrichmentStatus, EnrichmentFailureCategory.RateLimited);
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var browse = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);
        var browseBody = await browse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var details = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var detailsBody = await details.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        browse.StatusCode.ShouldBe(HttpStatusCode.OK);
        details.StatusCode.ShouldBe(HttpStatusCode.OK);
        browseBody.GetProperty("items")[0].GetProperty("enrichmentStatus").GetString().ShouldBe(status);
        ShouldCarryJsonNull(browseBody.GetProperty("items")[0], "failureCategory", "failureMessage");
        detailsBody.GetProperty("enrichmentStatus").GetString().ShouldBe(status);
        ShouldCarryJsonNull(detailsBody, "failureCategory", "failureMessage");
    }

    [Fact]
    public async Task FailureProjection_NeverSerializesRawExceptionText()
    {
        // arrange
        catalog.Summaries = [FailedSummary(EnrichmentFailureCategory.DuplicateImdbId)];
        catalog.Details = FailedDetails(EnrichmentFailureCategory.DuplicateImdbId);
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var browse = await client.GetAsync($"{BrowseRoute}?{RequiredQuery}", cancellationToken);
        var browseText = await browse.Content.ReadAsStringAsync(cancellationToken);
        var details = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var detailsText = await details.Content.ReadAsStringAsync(cancellationToken);

        // assert
        foreach (var text in new[] { browseText, detailsText })
        {
            text.ShouldNotContain("Exception");
            text.ShouldNotContain("   at ");
            text.ShouldNotContain("StackTrace");
            text.ShouldNotContain("Npgsql");
        }
    }

    [Fact]
    public async Task GetMovieDetails_PopulatedMetadata_MapsEveryFrozenScalarMember()
    {
        // arrange
        catalog.Details = DetailsWithFullMetadata();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        ShouldCarryExactly(body, DetailsPropertyNames);
        body.GetProperty("enrichmentStatus").GetString().ShouldBe("Enriched");
        body.GetProperty("isInWatchlist").ValueKind.ShouldBe(JsonValueKind.True);
        body.GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Number);
        body.GetProperty("id").GetInt32().ShouldBe(7);
        body.GetProperty("title").ValueKind.ShouldBe(JsonValueKind.String);
        body.GetProperty("title").GetString().ShouldBe("Heat");
        body.GetProperty("path").ValueKind.ShouldBe(JsonValueKind.String);
        body.GetProperty("path").GetString().ShouldBe("Heat/Heat.mkv");
        body.GetProperty("format").ValueKind.ShouldBe(JsonValueKind.String);
        body.GetProperty("format").GetString().ShouldBe("mkv");
        var metadata = body.GetProperty("metadata");
        ShouldCarryExactly(metadata, MetadataPropertyNames);
        metadata.GetProperty("title").ValueKind.ShouldBe(JsonValueKind.String);
        metadata.GetProperty("title").GetString().ShouldBe("Heat");
        metadata.GetProperty("synopsis").ValueKind.ShouldBe(JsonValueKind.String);
        metadata.GetProperty("synopsis").GetString().ShouldBe("A thief steals the negatives.");
        metadata.GetProperty("releaseYear").ValueKind.ShouldBe(JsonValueKind.Number);
        metadata.GetProperty("releaseYear").GetInt32().ShouldBe(1995);
        metadata.GetProperty("runtime").ValueKind.ShouldBe(JsonValueKind.Number);
        metadata.GetProperty("runtime").GetInt32().ShouldBe(131);
        metadata.GetProperty("imdbRating").ValueKind.ShouldBe(JsonValueKind.Number);
        metadata.GetProperty("imdbRating").GetDecimal().ShouldBe(8.3m);
        metadata.GetProperty("imdbId").ValueKind.ShouldBe(JsonValueKind.String);
        metadata.GetProperty("imdbId").GetString().ShouldBe("tt0113277");
        metadata.GetProperty("trailerKey").ValueKind.ShouldBe(JsonValueKind.String);
        metadata.GetProperty("trailerKey").GetString().ShouldBe(TrailerKey);
    }

    [Fact]
    public async Task GetMovieDetails_AboutFieldsPopulated_ProjectsTheStoredValuesInOrder()
    {
        // arrange
        catalog.Details = DetailsWithAboutMetadata(
            writers: ["Michael Mann", "Peter Brown"],
            genres: ["Crime", "Drama"],
            collectionName: "Heat Collection");
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var metadata = body.GetProperty("metadata");
        ShouldCarryExactly(metadata, MetadataPropertyNames);
        metadata.GetProperty("writers").ValueKind.ShouldBe(JsonValueKind.Array);
        metadata.GetProperty("writers").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["Michael Mann", "Peter Brown"]);
        metadata.GetProperty("genres").ValueKind.ShouldBe(JsonValueKind.Array);
        metadata.GetProperty("genres").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["Crime", "Drama"]);
        metadata.GetProperty("collectionName").GetString().ShouldBe("Heat Collection");
    }

    [Fact]
    public async Task GetMovieDetails_AboutFieldsWithoutWriters_ProjectsEmptyArrayAndStoredGenres()
    {
        // arrange
        catalog.Details = DetailsWithAboutMetadata(genres: ["Crime", "Thriller"]);
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var metadata = body.GetProperty("metadata");
        ShouldCarryExactly(metadata, MetadataPropertyNames);
        metadata.GetProperty("writers").ValueKind.ShouldBe(JsonValueKind.Array);
        metadata.GetProperty("writers").EnumerateArray().ShouldBeEmpty();
        metadata.GetProperty("genres").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["Crime", "Thriller"]);
        ShouldCarryJsonNull(metadata, "collectionName");
    }

    [Fact]
    public async Task GetMovieDetails_SparseMetadataAboutFields_ProjectsEmptyArraysAndExplicitNull()
    {
        // arrange
        catalog.Details = DetailsWithSparseMetadata();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var metadata = body.GetProperty("metadata");
        ShouldCarryExactly(metadata, MetadataPropertyNames);
        metadata.GetProperty("writers").ValueKind.ShouldBe(JsonValueKind.Array);
        metadata.GetProperty("writers").EnumerateArray().ShouldBeEmpty();
        metadata.GetProperty("genres").ValueKind.ShouldBe(JsonValueKind.Array);
        metadata.GetProperty("genres").EnumerateArray().ShouldBeEmpty();
        ShouldCarryJsonNull(metadata, "collectionName");
    }

    [Fact]
    public async Task GetMovieDetails_AbsentMetadata_KeepsMetadataPresentAsJsonNull()
    {
        // arrange
        catalog.Details = KnownDetails();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ShouldCarryExactly(body, DetailsPropertyNames);
        body.GetProperty("enrichmentStatus").GetString().ShouldBe("NotFound");
        body.GetProperty("format").GetString().ShouldBe("mkv");
        body.GetProperty("isInWatchlist").GetBoolean().ShouldBeTrue();
        ShouldCarryJsonNull(body, "metadata");
    }

    [Fact]
    public async Task GetMovieDetails_NullableMetadataMembers_StayPresentAsJsonNull()
    {
        // arrange
        catalog.Details = DetailsWithSparseMetadata();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var metadata = body.GetProperty("metadata");
        ShouldCarryExactly(metadata, MetadataPropertyNames);
        metadata.GetProperty("title").GetString().ShouldBe("Heat");
        ShouldCarryJsonNull(metadata, "synopsis", "releaseYear", "runtime", "imdbRating", "imdbId", "trailerKey");
    }

    [Fact]
    public async Task GetMovieDetails_UnknownPositiveId_BubblesTheHandlerNotFound()
    {
        // arrange
        catalog.Details = null;
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("999"), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        catalog.DetailsIds.ShouldHaveSingleItem().ShouldBe(new MovieId(999));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task GetMovieDetails_NonPositiveId_ReturnsNotFoundWithoutDispatching(string id)
    {
        // arrange
        catalog.Details = KnownDetails();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl(id), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        catalog.DetailsIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetMovieDetails_NonIntegerId_MissesTheRouteAndReturnsAProblemBody()
    {
        // arrange
        catalog.Details = KnownDetails();
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DetailsUrl("abc"), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        catalog.DetailsIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task DeleteMovie_PresentId_ReturnsNoContentWithEmptyBodyAndNoRequestPayload()
    {
        // arrange
        await using var host = WithDeleteHandler();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.DeleteAsync(DetailsUrl("7"), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        body.ShouldBe(string.Empty);
        deleteHandler.Ids.ShouldHaveSingleItem().ShouldBe(new MovieId(7));
    }

    [Fact]
    public async Task DeleteMovie_AbsentId_ReturnsNotFoundProblem()
    {
        // arrange
        deleteHandler.Absent = true;
        await using var host = WithDeleteHandler();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.DeleteAsync(DetailsUrl("999"), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        deleteHandler.Ids.ShouldHaveSingleItem().ShouldBe(new MovieId(999));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task DeleteMovie_NonPositiveId_ReturnsNotFoundWithoutDispatching(string id)
    {
        // arrange
        await using var host = WithDeleteHandler();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.DeleteAsync(DetailsUrl(id), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        deleteHandler.Ids.ShouldBeEmpty();
    }

    [Fact]
    public async Task DeleteMovie_NonIntegerId_MissesTheRouteAndReturnsAProblemBody()
    {
        // arrange
        await using var host = WithDeleteHandler();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.DeleteAsync(DetailsUrl("abc"), cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
        deleteHandler.Ids.ShouldBeEmpty();
    }

    [Fact]
    public async Task UnknownRoute_ReceivesAProblemBodyFromStatusCodePages()
    {
        // arrange
        await using var catalogFactory = WithCatalog();
        using var client = catalogFactory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync("/api/no-such-route", cancellationToken);

        // assert
        await ReadNotFoundAsync(response, cancellationToken);
    }

    [Fact]
    public void LibraryEndpoints_StartedComposition_DeclareNamesSummariesAndMatchingProblemMetadata()
    {
        // arrange
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();

        // act
        var endpoints = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => (Endpoint: endpoint, Name: endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName))
            .Where(pair => pair.Name is not null)
            .ToDictionary(pair => pair.Name.ShouldNotBeNull(), pair => pair.Endpoint, StringComparer.Ordinal);

        // assert
        endpoints.Keys.ShouldBe(
            [
                "BrowseMovies",
                "GetMovieDetails",
                "DeleteMovie",
                "ImportMovie",
                "ListImportCandidates",
                "ImportLibraryFolders",
                "RescanLibrary",
                "RescanMovie",
                "RequestEnrichment",
                "MatchMovieImdbId",
                "AddToWatchlist",
                "RemoveFromWatchlist",
                "PlayMovie",
                "GetPlaybackCapabilities",
                "GetGenres",
                "GetFolderCollections",
                "GetPeople",
                "GetDirectors",
                "MarkWatched",
                "UnmarkWatched",
                "MarkNotInterested",
                "UnmarkNotInterested",
                "SetMovieReview",
                "GetRecommendations",
                "GetRecommendationRows",
                "GetOutsideLibraryRecommendations",
                "RecordOutsideLibraryChoice",
                "RemoveOutsideLibraryChoice",
                "GetMovieThumbnail",
                "StreamMovie",
                "GetHlsPlaylist",
                "GetHlsInit",
                "GetHlsSegment",
                "ListSubtitleLanguages",
                "SearchMovieSubtitles",
                "ListMovieSubtitleTracks",
                "GetMovieSubtitleContent",
                "GetMovieSubtitleTiming",
                "DownloadMovieSubtitle",
                "GetMovieSubtitleSidecar",
                "GetVersion",
                "GetStatus",
                "RunLiveStatusChecks",
            ],
            ignoreOrder: true);
        ShouldDescribe(endpoints["BrowseMovies"], BrowseResponseType, StatusCodes.Status422UnprocessableEntity);
        ShouldDescribe(endpoints["GetMovieDetails"], DetailsResponseType, StatusCodes.Status404NotFound);
    }

    private static void ShouldDescribe(RouteEndpoint endpoint, string successTypeName, int problemStatus)
    {
        // arrange
        var responses = endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().ToList();
        var successTypes = responses
            .Where(item => item.StatusCode == StatusCodes.Status200OK)
            .Select(item => item.Type?.FullName ?? string.Empty)
            .ToList();

        // act
        var summary = endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>();

        // assert
        summary.ShouldNotBeNull();
        summary.Summary.ShouldNotBeNullOrWhiteSpace();
        successTypes.ShouldContain(successTypeName, Declared(responses));
        responses.ShouldContain(item => item.StatusCode == problemStatus && item.Type == typeof(ProblemDetails));
    }

    private static string Declared(List<IProducesResponseTypeMetadata> responses) =>
        "declared responses: " + string.Join(
            " | ",
            responses.Select(item =>
                $"{item.StatusCode.ToString(CultureInfo.InvariantCulture)}={item.Type?.FullName ?? "none"}"));

    private static readonly string[] SummaryPropertyNames =
    [
        "id", "title", "posterUrl", "releaseYear", "runtime", "imdbRating", "enrichmentStatus",
        "isInWatchlist", "isWatched", "isNotInterested", "review", "failureCategory", "failureMessage",
    ];

    private static readonly string[] DetailsPropertyNames =
    [
        "id", "title", "path", "format", "metadata", "isInWatchlist", "isWatched", "isNotInterested",
        "review", "enrichmentStatus", "failureCategory", "failureMessage",
    ];

    private static readonly string[] MetadataPropertyNames =
    [
        "title", "synopsis", "releaseYear", "runtime", "imdbRating", "imdbId", "posterUrl",
        "rottenTomatoesRating", "metaScore", "directors", "actors", "writers", "genres",
        "collectionName", "trailerKey",
    ];

    private static string DetailsUrl(string id) => $"{BrowseRoute}/{id}";

    private WebApplicationFactory<Program> WithCatalog() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<IMovieCatalog>(catalog)));

    private WebApplicationFactory<Program> WithDeleteHandler() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.Replace(ServiceDescriptor.Singleton<ICommandHandler<DeleteMovieCommand, Unit>>(deleteHandler))));

    private static async Task<JsonElement> ReadProblemAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        TraceId(problem).ShouldNotBeNullOrWhiteSpace();
        return problem;
    }

    private static async Task ReadNotFoundAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        TraceId(problem).ShouldNotBeNullOrWhiteSpace();
    }

    private static string? TraceId(JsonElement problem) =>
        problem.TryGetProperty("traceId", out var traceId) ? traceId.GetString() : null;

    private static void ShouldCarryExactly(JsonElement element, params string[] names) =>
        PropertyNames(element).ShouldBe(names, ignoreOrder: true);

    private static void ShouldCarryJsonNull(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            element.TryGetProperty(name, out var value).ShouldBeTrue($"'{name}' must stay present in the frozen shape.");
            value.ValueKind.ShouldBe(JsonValueKind.Null, $"'{name}' must be JSON null.");
        }
    }

    private static IEnumerable<string> PropertyNames(JsonElement element) =>
        element.EnumerateObject().Select(property => property.Name);

    private static void ShouldFailField(JsonElement problem, string field) =>
        Fields(problem).ShouldContain(field);

    private static IEnumerable<string> Fields(JsonElement problem) =>
        problem.GetProperty("errors")
            .EnumerateObject()
            .Select(property => property.Name);

    private static IEnumerable<string> ErrorFields(object? errors) =>
        ((JsonElement)errors.ShouldNotBeNull()).EnumerateObject()
            .Select(property => property.Name);

    private static MovieSummary FailedSummary(EnrichmentFailureCategory? category) =>
        SummaryWith(EnrichmentStatus.Failed, category);

    private static MovieSummary SummaryWith(EnrichmentStatus status, EnrichmentFailureCategory? category) =>
        new(new MovieId(1), "Heat", null, null, null, null, status, true, false, Review.None, category);

    private static MovieDetails FailedDetails(EnrichmentFailureCategory? category) =>
        DetailsWith(EnrichmentStatus.Failed, category);

    private static MovieDetails DetailsWith(EnrichmentStatus status, EnrichmentFailureCategory? category) =>
        new(
            new MovieId(7),
            "Heat",
            new LibraryPath("Heat/Heat.mkv"),
            new MediaFormat(".MKV"),
            null,
            true,
            false,
            Review.None,
            status,
            category);

    private static MovieDetails KnownDetails() =>
        DetailsWith(EnrichmentStatus.NotFound, category: null);

    private static MovieDetails DetailsWithAboutMetadata(
        IEnumerable<string>? writers = null,
        IEnumerable<string>? genres = null,
        string? collectionName = null) =>
        new(
            new MovieId(7),
            "Heat",
            new LibraryPath("Heat/Heat.mkv"),
            new MediaFormat(".MKV"),
            new MovieMetadata(
                "Heat",
                directors: ["Michael Mann"],
                actors: ["Al Pacino", "Robert De Niro"],
                genres: genres,
                writers: writers,
                collectionId: collectionName is null ? null : 7,
                collectionName: collectionName,
                trailerKey: TrailerKey),
            true,
            false,
            Review.None,
            EnrichmentStatus.Enriched,
            FailureCategory: null);

    private static MovieDetails DetailsWithFullMetadata() =>
        new(
            new MovieId(7),
            "Heat",
            new LibraryPath("Heat/Heat.mkv"),
            new MediaFormat(".MKV"),
            new MovieMetadata(
                "Heat",
                "A thief steals the negatives.",
                new ReleaseYear(1995, Clock),
                new Runtime(131),
                new ImdbRating(8.3m),
                new ImdbId("tt0113277"),
                trailerKey: TrailerKey),
            true,
            false,
            Review.None,
            EnrichmentStatus.Enriched,
            FailureCategory: null);

    private static MovieDetails DetailsWithSparseMetadata() =>
        new(
            new MovieId(7),
            "Heat",
            new LibraryPath("Heat/Heat.mkv"),
            new MediaFormat(".MKV"),
            new MovieMetadata("Heat"),
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched,
            FailureCategory: null);

    private static MovieQuery Accepted() => new()
    {
        Sort = MovieSort.Title,
        Direction = SortDirection.Ascending,
        Page = new Page(1, 20),
    };

    private sealed class RecordingDeleteHandler : ICommandHandler<DeleteMovieCommand, Unit>
    {
        public List<MovieId> Ids { get; } = [];

        public bool Absent { get; set; }

        public Task<Unit> HandleAsync(DeleteMovieCommand command, CancellationToken cancellationToken)
        {
            Ids.Add(command.Id);
            return Absent
                ? Task.FromException<Unit>(new NotFoundException())
                : Task.FromResult(Unit.Value);
        }
    }

    private sealed class RecordingMovieCatalog : IMovieCatalog
    {
        public List<MovieQuery> Queries { get; } = [];

        public List<MovieId> DetailsIds { get; } = [];

        public MovieDetails? Details { get; set; }

        public IReadOnlyList<MovieSummary>? Summaries { get; set; }

        public Task<PagedResult<MovieSummary>> BrowseAsync(MovieQuery query, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(query);
            ct.ThrowIfCancellationRequested();
            Queries.Add(query);
            IReadOnlyList<MovieSummary> items = Summaries
                ?? [new MovieSummary(new MovieId(1), "Heat", null, null, null, null, EnrichmentStatus.Pending, true, false, Review.None)];
            return Task.FromResult(new PagedResult<MovieSummary>([.. items], items.Count));
        }

        public Task<MovieDetails?> GetDetailsAsync(MovieId id, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(id);
            ct.ThrowIfCancellationRequested();
            DetailsIds.Add(id);
            return Task.FromResult(Details);
        }

        public Task<IReadOnlyList<GenreFacet>> GetGenresAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<GenreFacet>>([]);
        }

        public Task<IReadOnlyList<FolderCollectionFacet>> GetFolderCollectionsAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<FolderCollectionFacet>>([]);
        }

        public Task<GenreCounts> GetGenreCountsAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new GenreCounts(0, new Dictionary<string, long>()));
        }

        public Task<KeywordCounts> GetKeywordCountsAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>()));
        }

        public Task<IReadOnlyList<PersonFacet>> GetPeopleAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<PersonFacet>>([]);
        }

        public Task<IReadOnlyList<PersonFacet>> LookupPeopleAsync(PersonLookup lookup, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(lookup);
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<PersonFacet>>([]);
        }

        public Task<IReadOnlyList<DirectorFacet>> GetDirectorsAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<DirectorFacet>>([]);
        }
    }
}
