using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class FacetEndpointsTests(ApiHostFactory factory) : IClassFixture<ApiHostFactory>
{
    private const string GenresRoute = "/api/genres";
    private const string FolderCollectionsRoute = "/api/folder-collections";
    private const string PeopleRoute = "/api/people";
    private const string DirectorsRoute = "/api/directors";
    private const string ProblemDetailsJson = "application/problem+json";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();

    [Fact]
    public async Task GetGenres_WithStoredGenres_ReturnsScalarArrayOfIdAndName()
    {
        // arrange
        IReadOnlyList<GenreFacet> genres = [new GenreFacet(1, "Drama", 3), new GenreFacet(2, "Thriller", 0)]; catalog.GetGenresAsync(Arg.Any<CancellationToken>()).Returns(genres);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(GenresRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        var items = body.EnumerateArray().ToList();
        items.Count.ShouldBe(2);
        items[0].GetProperty("id").GetInt32().ShouldBe(1);
        items[0].GetProperty("name").GetString().ShouldBe("Drama");
        items[0].GetProperty("movieCount").GetInt32().ShouldBe(3);
        items[1].GetProperty("id").GetInt32().ShouldBe(2);
        items[1].GetProperty("name").GetString().ShouldBe("Thriller");
        items[1].GetProperty("movieCount").GetInt32().ShouldBe(0);
        PropertyNames(items[0]).ShouldBe(["id", "name", "movieCount"], ignoreOrder: true);
        await catalog.Received(1).GetGenresAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetGenres_WithNoStoredGenres_ReturnsEmptyArray()
    {
        // arrange
        IReadOnlyList<GenreFacet> genres = [];
        catalog.GetGenresAsync(Arg.Any<CancellationToken>()).Returns(genres);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(GenresRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        body.ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task GetFolderCollections_WithStoredCollections_ReturnsScalarArrayOfNameAndCount()
    {
        // arrange
        IReadOnlyList<FolderCollectionFacet> collections = [new FolderCollectionFacet("007 James Bond Collection", 4), new FolderCollectionFacet("Dune Collection", 1)];
        catalog.GetFolderCollectionsAsync(Arg.Any<CancellationToken>()).Returns(collections);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(FolderCollectionsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        var items = body.EnumerateArray().ToList();
        items.Count.ShouldBe(2);
        items[0].GetProperty("name").GetString().ShouldBe("007 James Bond Collection");
        items[0].GetProperty("movieCount").GetInt32().ShouldBe(4);
        items[1].GetProperty("name").GetString().ShouldBe("Dune Collection");
        items[1].GetProperty("movieCount").GetInt32().ShouldBe(1);
        PropertyNames(items[0]).ShouldBe(["name", "movieCount"], ignoreOrder: true);
        await catalog.Received(1).GetFolderCollectionsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetFolderCollections_WithNoStoredCollections_ReturnsEmptyArray()
    {
        // arrange
        catalog.GetFolderCollectionsAsync(Arg.Any<CancellationToken>()).Returns([]);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(FolderCollectionsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        body.ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetArrayLength().ShouldBe(0);
        await catalog.Received(1).GetFolderCollectionsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPeople_ActorRole_ReturnsScalarArrayPreservingSharedNames()
    {
        // arrange
        IReadOnlyList<PersonFacet> people = [new PersonFacet(1, "Chase"), new PersonFacet(2, "Chase")];
        catalog.GetPeopleAsync(Arg.Any<CancellationToken>()).Returns(people);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync($"{PeopleRoute}?role=actor", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        var items = body.EnumerateArray().ToList();
        items.Count.ShouldBe(2);
        items.Select(item => item.GetProperty("id").GetInt32()).ShouldBe([1, 2], ignoreOrder: true);
        items.Select(item => item.GetProperty("name").GetString()).ShouldBe(
            ["Chase", "Chase"],
            ignoreOrder: true);
        PropertyNames(items[0]).ShouldBe(["id", "name"], ignoreOrder: true);
        await catalog.Received(1).GetPeopleAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("role=")]
    [InlineData("role=actor&role=actor")]
    [InlineData("role=director")]
    public async Task GetPeople_InvalidRole_ReturnsUnprocessableEntityProblem(string query)
    {
        // arrange
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        var url = query.Length == 0 ? PeopleRoute : $"{PeopleRoute}?{query}";

        // act
        var response = await client.GetAsync(url, cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        Fields(problem).ShouldContain("role");
        await catalog.DidNotReceive().GetPeopleAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetDirectors_WithLinkedDirectors_ReturnsScalarArrayOfIdNameAndMovieCount()
    {
        // arrange
        IReadOnlyList<DirectorFacet> directors = [new DirectorFacet(1, "Nolan", 3), new DirectorFacet(2, "Nolan", 1)];
        catalog.GetDirectorsAsync(Arg.Any<CancellationToken>()).Returns(directors);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DirectorsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        var items = body.EnumerateArray().ToList();
        items.Count.ShouldBe(2);
        items[0].GetProperty("id").GetInt32().ShouldBe(1);
        items[0].GetProperty("name").GetString().ShouldBe("Nolan");
        items[0].GetProperty("movieCount").GetInt32().ShouldBe(3);
        items[1].GetProperty("id").GetInt32().ShouldBe(2);
        items[1].GetProperty("name").GetString().ShouldBe("Nolan");
        items[1].GetProperty("movieCount").GetInt32().ShouldBe(1);
        PropertyNames(items[0]).ShouldBe(["id", "name", "movieCount"], ignoreOrder: true);
        await catalog.Received(1).GetDirectorsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetDirectors_WithNoLinkedDirectors_ReturnsEmptyArray()
    {
        // arrange
        IReadOnlyList<DirectorFacet> directors = [];
        catalog.GetDirectorsAsync(Arg.Any<CancellationToken>()).Returns(directors);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DirectorsRoute, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task GetDirectors_WithoutRoleParameter_DoesNotRequireARole()
    {
        // arrange
        IReadOnlyList<DirectorFacet> directors = [new DirectorFacet(4, "Bigelow", 2)];
        catalog.GetDirectorsAsync(Arg.Any<CancellationToken>()).Returns(directors);
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var response = await client.GetAsync(DirectorsRoute, cancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await catalog.Received(1).GetDirectorsAsync(Arg.Any<CancellationToken>());
    }

    private WebApplicationFactory<Program> CreateHost() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton(catalog)));

    private static IEnumerable<string> PropertyNames(JsonElement item) =>
        item.EnumerateObject().Select(property => property.Name);

    private static IEnumerable<string> Fields(JsonElement problem) =>
        problem.GetProperty("errors").EnumerateObject().Select(property => property.Name);
}
