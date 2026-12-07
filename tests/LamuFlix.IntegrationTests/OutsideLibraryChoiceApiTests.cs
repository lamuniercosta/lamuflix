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
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class OutsideLibraryChoiceApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string ChoiceRoutePrefix = "/api/recommendations/not-in-library/";
    private const string DiscoveryRoute = "/api/recommendations/not-in-library";

    private readonly ApiHostFactory factory = new(
        false,
        additionalSettings:
        [
            new KeyValuePair<string, string?>("ConnectionStrings:DefaultConnection", fixture.ConnectionString),
        ]);

    public async ValueTask InitializeAsync() =>
        await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync()
    {
        factory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("liked", "liked")]
    [InlineData("watched", "watched")]
    [InlineData("notInterested", "not-interested")]
    public async Task PutThenGet_CommittedChoice_HidesExactIdWithoutProviderWorkAndKeepsSibling(
        string wireValue,
        string storedValue)
    {
        // arrange
        const int chosenId = 901;
        const int siblingId = 902;
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedCandidateAsync(chosenId, "Chosen title", "/chosen.jpg", cancellationToken);
        await SeedCandidateAsync(siblingId, "Sibling title", "/sibling.jpg", cancellationToken);
        List<int> resolved = [];
        var resolver = EvidenceResolver(resolved, collectionId: 77);
        var requests = new RequestRecorder();
        await using var host = CreateHost(resolver, requests);
        using var client = host.CreateClient();

        // act
        var put = await client.PutAsync(ChoiceRoute(chosenId), JsonContent.Create(new { choice = wireValue }),
            cancellationToken);
        await using var readContext = fixture.CreateMigratedContext();
        var stored = await readContext.Set<OutsideLibraryChoiceRecord>()
            .SingleAsync(row => row.TmdbId == chosenId, cancellationToken);
        var get = await client.GetAsync(DiscoveryRoute, cancellationToken);
        var body = await get.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        // assert
        put.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        stored.Choice.WireValue.ShouldBe(wireValue);
        stored.Choice.StoredValue.ShouldBe(storedValue);
        stored.Title.ShouldBe("Chosen title");
        stored.ReleaseYear.ShouldBe(2001);
        stored.PosterPath.ShouldBe("/chosen.jpg");
        var now = TimeProvider.System.GetUtcNow();
        stored.RecordedAtUtc.ShouldBeInRange(now.AddMinutes(-5), now.AddMinutes(5));
        var cards = body.GetProperty("cards").EnumerateArray().ToArray();
        cards.Select(card => card.GetProperty("tmdbId").GetInt32()).ShouldBe([siblingId]);
        cards.Single().GetProperty("reason").GetString().ShouldBe("Recommended for Source for 902");
        resolved.ShouldBe([siblingId]);
        requests.Uris.ShouldBeEmpty();
    }

    [Fact]
    public async Task PutChoice_NoLocalSnapshot_ReturnsNoContentWithNullMetadataAndDoesNoProviderWork()
    {
        // arrange
        const int chosenId = 911;
        var cancellationToken = TestContext.Current.CancellationToken;
        List<int> resolved = [];
        var requests = new RequestRecorder();
        await using var host = CreateHost(EvidenceResolver(resolved), requests);
        using var client = host.CreateClient();

        // act
        var put = await client.PutAsync(ChoiceRoute(chosenId), JsonContent.Create(new { choice = "watched" }),
            cancellationToken);
        await using var readContext = fixture.CreateMigratedContext();
        var stored = await readContext.Set<OutsideLibraryChoiceRecord>()
            .SingleAsync(row => row.TmdbId == chosenId, cancellationToken);

        // assert
        put.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        stored.Choice.ShouldBe(OutsideLibraryChoice.Watched);
        stored.Title.ShouldBeNull();
        stored.ReleaseYear.ShouldBeNull();
        stored.PosterPath.ShouldBeNull();
        resolved.ShouldBeEmpty();
        requests.Uris.ShouldBeEmpty();
    }

    [Fact]
    public async Task PutChoice_DifferentChoiceForSameId_ReplacesTheRealDatabaseRow()
    {
        // arrange
        const int chosenId = 921;
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedCandidateAsync(chosenId, "Chosen title", null, cancellationToken);
        await using var host = CreateHost(EvidenceResolver([]), new RequestRecorder());
        using var client = host.CreateClient();

        // act
        var first = await client.PutAsync(ChoiceRoute(chosenId), JsonContent.Create(new { choice = "liked" }),
            cancellationToken);
        var second = await client.PutAsync(ChoiceRoute(chosenId),
            JsonContent.Create(new { choice = "notInterested" }), cancellationToken);
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);

        // assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rows.ShouldHaveSingleItem().Choice.ShouldBe(OutsideLibraryChoice.NotInterested);
    }

    [Fact]
    public async Task PutChoice_ConcurrentSameIdWrites_BothReturnNoContentWithOneRow()
    {
        // arrange
        const int chosenId = 931;
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = CreateHost(EvidenceResolver([]), new RequestRecorder());
        using var client = host.CreateClient();

        // act
        var writes = await Task.WhenAll(
            client.PutAsync(ChoiceRoute(chosenId), JsonContent.Create(new { choice = "liked" }), cancellationToken),
            client.PutAsync(ChoiceRoute(chosenId), JsonContent.Create(new { choice = "watched" }), cancellationToken));
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);

        // assert
        writes.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NoContent);
        rows.ShouldHaveSingleItem().Choice.ShouldBeOneOf(OutsideLibraryChoice.Liked, OutsideLibraryChoice.Watched);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ChoiceRoutes_NonPositiveId_ReturnsProblemDetailsWithTraceId(int tmdbId)
    {
        // arrange
        await using var host = CreateHost(EvidenceResolver([]), new RequestRecorder());
        using var client = host.CreateClient();

        // act
        var put = await client.PutAsync(ChoiceRoute(tmdbId), JsonContent.Create(new { choice = "liked" }),
            TestContext.Current.CancellationToken);
        var remove = await client.DeleteAsync(ChoiceRoute(tmdbId), TestContext.Current.CancellationToken);

        // assert
        await ReadProblemAsync(put);
        await ReadProblemAsync(remove);
    }

    private static string ChoiceRoute(int tmdbId) =>
        $"{ChoiceRoutePrefix}{tmdbId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/choice";

    private static async Task ReadProblemAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("status").GetInt32().ShouldBe(400);
        problem.TryGetProperty("traceId", out _).ShouldBeTrue(problem.GetRawText());
    }

    private static IOutsideLibraryEvidenceResolver EvidenceResolver(
        List<int> resolved,
        int? collectionId = null)
    {
        var resolver = Substitute.For<IOutsideLibraryEvidenceResolver>();
        resolver.ResolveAsync(
                Arg.Any<int>(),
                Arg.Any<CandidateImdbEvidence?>(),
                Arg.Any<OutsideLibraryEvidenceBudget>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var tmdbId = call.Arg<int>();
                resolved.Add(tmdbId);
                return new ValueTask<CandidateImdbEvidence?>(new CandidateImdbEvidence(
                    $"tt{tmdbId:0000000}",
                    collectionId,
                    8.0m,
                    5000,
                    CandidateEvidenceOutcome.Complete,
                    TimeProvider.System.GetUtcNow().AddDays(30)));
            });
        return resolver;
    }

    private WebApplicationFactory<Program> CreateHost(
        IOutsideLibraryEvidenceResolver resolver,
        RequestRecorder requests) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = fixture.ConnectionString,
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = "true",
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = "configured-key",
                    [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "https://example.invalid/",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(resolver));
                services.ConfigureHttpClientDefaults(client =>
                    client.AddHttpMessageHandler(() => new CountingHandler(requests)));
            });
        });

    private async Task SeedCandidateAsync(
        int tmdbId,
        string title,
        string? posterPath,
        CancellationToken cancellationToken)
    {
        await using var context = fixture.CreateMigratedContext();
        var source = MovieCatalogSeed.Create($"Source for {tmdbId}", $"C:/library/source-{tmdbId}");
        source.Review = Review.Liked;
        context.Movies.Add(source);
        await context.SaveChangesAsync(cancellationToken);
        context.Set<MovieRecommendationRecord>().Add(new MovieRecommendationRecord
        {
            SourceMovieId = source.Id,
            RecommendedTmdbId = tmdbId,
            Title = title,
            ReleaseYear = 2001,
            PosterPath = posterPath,
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    private sealed class RequestRecorder
    {
        internal List<Uri?> Uris { get; } = [];
    }

    private sealed class CountingHandler(RequestRecorder recorder) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            recorder.Uris.Add(request.RequestUri);
            return base.SendAsync(request, cancellationToken);
        }
    }
}
