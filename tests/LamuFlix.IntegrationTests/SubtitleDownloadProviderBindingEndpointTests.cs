using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(SubtitleEndpointCollection))]
public sealed class SubtitleDownloadProviderBindingEndpointTests(ApiHostFactory factory) : IDisposable
{
    private const int KnownId = 21;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string ReleaseName = "Heat.1995.1080p-GROUP";
    private const string SentinelKey = "sentinel-provider-key";
    private const string ProblemDetailsJson = "application/problem+json";
    private const string SharedReference = "the-same-server-owned-reference";

    private static readonly byte[] SidecarPayload =
        "1\n00:00:01,000 --> 00:00:02,000\nhello subtitle\n"u8.ToArray();

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly TemporaryLibrary library = new();

    public void Dispose() => library.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BoundProviderBrokenWithUsableSibling_ReturnsLegacy409WithoutProvidersAndZeroPaidCalls(
        bool unsafeProvider)
    {
        // arrange
        CatalogReturns();
        var beta = Usable("Beta");
        await using var host = CreateHost(
            [unsafeProvider ? Unsafe("Alpha") : MissingKey("Alpha"), beta],
            ["Alpha", "Beta"]);
        using var client = host.CreateClient();
        var candidateId = BoundCandidate(host);

        // act
        using var response = await PostDownloadAsync(client, candidateId);

        // assert
        await AssertDownloadProblemAsync(response, HttpStatusCode.Conflict, "provider_not_configured");
        beta.DownloadCalls.ShouldBe(0);
    }

    [Fact]
    public async Task ReadOnlyLibraryWinsOverBoundProviderConfigurationBeforeAnyPaidCall()
    {
        // arrange
        CatalogReturns();
        var alpha = MissingKey("Alpha");
        var beta = Usable("Beta");
        await using var host = CreateHost([alpha, beta], ["Alpha", "Beta"], saveEnabled: false);
        using var client = host.CreateClient();
        var candidateId = BoundCandidate(host);

        // act
        using var response = await PostDownloadAsync(client, candidateId);

        // assert
        await AssertDownloadProblemAsync(response, HttpStatusCode.Conflict, "read_only_library");
        alpha.DownloadCalls.ShouldBe(0);
        beta.DownloadCalls.ShouldBe(0);
    }

    [Fact]
    public async Task StaleCandidate_ReturnsLegacy400WithoutProvidersAndZeroPaidCalls()
    {
        // arrange
        CatalogReturns();
        var alpha = Usable("Alpha");
        var beta = Usable("Beta");
        await using var host = CreateHost([alpha, beta], ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var response = await PostDownloadAsync(client, "0123456789abcdef0123456789abcdef");

        // assert
        await AssertDownloadProblemAsync(response, HttpStatusCode.BadRequest, "stale_candidate");
        alpha.DownloadCalls.ShouldBe(0);
        beta.DownloadCalls.ShouldBe(0);
    }

    [Fact]
    public async Task OverCapacityAggregate_OnlyPublishesImmediatelyResolvableTokens()
    {
        // arrange
        CatalogReturns();
        var alpha = Usable("Alpha", fileId: 101, release: ReleaseName);
        var beta = Usable("Beta", fileId: 202, release: "Heat.1995.1080p-OTHER");
        await using var host = CreateHost(
            [alpha, beta],
            ["Alpha", "Beta"],
            candidateStoreMaxEntries: 2);
        using var client = host.CreateClient();

        // act
        using var search = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles/search?language=en", TestContext.Current.CancellationToken);
        var searchBody = await search.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        search.StatusCode.ShouldBe(HttpStatusCode.OK, searchBody);
        using var document = JsonDocument.Parse(searchBody);
        var tokens = document.RootElement.GetProperty("candidates").EnumerateArray()
            .Select(candidate => candidate.GetProperty("candidateId").GetString().ShouldNotBeNull())
            .ToArray();

        // assert
        tokens.Length.ShouldBe(2);
        foreach (var token in tokens)
        {
            using var download = await PostDownloadAsync(client, token);
            download.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await download.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        alpha.DownloadCalls.ShouldBeGreaterThan(0);
        beta.DownloadCalls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task IdenticalReferencesFromTwoProviders_RouteToTheirOwnBoundProvider()
    {
        // arrange
        CatalogReturns();
        var alpha = Usable("Alpha", sharedReference: true);
        var beta = Usable("Beta", sharedReference: true);
        await using var host = CreateHost([alpha, beta], ["Alpha", "Beta"]);
        using var client = host.CreateClient();
        var binder = host.Services.GetRequiredService<SubtitleCandidateBinder>();
        var shared = new SubtitleCandidate(101, "en", 4, false, ReleaseName)
        {
            ProviderId = "Alpha",
            FileReference = SharedReference,
        };
        var betaToken = binder.Issue(
            new MovieId(KnownId), "en", shared with { ProviderId = "Beta" }, ReleaseName);
        var alphaToken = binder.Issue(new MovieId(KnownId), "en", shared, ReleaseName);

        // act
        using var betaDownload = await PostDownloadAsync(client, betaToken);
        using var alphaDownload = await PostDownloadAsync(client, alphaToken);

        // assert
        betaDownload.StatusCode.ShouldBe(HttpStatusCode.Created);
        alphaDownload.StatusCode.ShouldBe(HttpStatusCode.Created);
        alpha.DownloadCalls.ShouldBe(1);
        beta.DownloadCalls.ShouldBe(1);
        alpha.LastCandidate.ShouldNotBeNull().ProviderId.ShouldBe("Alpha");
        beta.LastCandidate.ShouldNotBeNull().ProviderId.ShouldBe("Beta");
    }

    private static string BoundCandidate(WebApplicationFactory<Program> host)
    {
        var binder = host.Services.GetRequiredService<SubtitleCandidateBinder>();
        return binder.Issue(
            new MovieId(KnownId),
            "en",
            new SubtitleCandidate(101, "en", 4, false, ReleaseName)
            {
                ProviderId = "Alpha",
                FileReference = SharedReference,
            },
            ReleaseName,
            SubtitleQuota.Unknown);
    }

    private WebApplicationFactory<Program> CreateHost(
        IReadOnlyList<StandIn> providers,
        IReadOnlyList<string> order,
        bool saveEnabled = true,
        int candidateStoreMaxEntries = SubtitlesOptions.DefaultCandidateStoreMaxEntries) =>
        factory.WithWebHostBuilder(builder =>
        {
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Features:LocalPlay"] = "false",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = library.Root,
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] =
                    saveEnabled ? "true" : "false",
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.CandidateStoreMaxEntries)}"] =
                    candidateStoreMaxEntries.ToString(CultureInfo.InvariantCulture),
            };
            for (var index = 0; index < order.Count; index++)
            {
                settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:{index}"] =
                    order[index];
            }

            foreach (var provider in providers)
            {
                var section = $"{SubtitlesOptions.SectionName}:{provider.ProviderId}";
                settings[$"{section}:{nameof(SubtitleProviderOptions.Enabled)}"] = "true";
                settings[$"{section}:{nameof(SubtitleProviderOptions.ApiKey)}"] = provider.ApiKey;
                settings[$"{section}:{nameof(SubtitleProviderOptions.UserAgent)}"] = "LamuFlix/test";
                settings[$"{section}:{nameof(SubtitleProviderOptions.BaseUrl)}"] = provider.BaseUrl;
                settings[$"{section}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)}:0"] = "dl.invalid";
                settings[$"{section}:{nameof(SubtitleProviderOptions.DownloadLinkHost)}"] = "dl.invalid";
                settings[$"{section}:{nameof(SubtitleProviderOptions.MaxDownloadBytes)}"] = "65536";
                settings[$"{section}:{nameof(SubtitleProviderOptions.RequestTimeout)}"] = "00:00:05";
                settings[$"{section}:{nameof(SubtitleProviderOptions.MinimumRequestGap)}"] = "00:00:00";
            }

            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISubtitleProvider>();
                services.AddSingleton(catalog);
                foreach (var provider in providers)
                {
                    services.AddSingleton<ISubtitleProvider>(provider);
                }
            });
        });

    private void CatalogReturns() =>
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>())
            .Returns(new MovieDetails(
                new MovieId(KnownId),
                "Heat",
                new LibraryPath(MovieFolder),
                new MediaFormat("mkv"),
                null,
                false,
                false,
                Review.None,
                EnrichmentStatus.Enriched));

    private static StandIn Usable(
        string providerId,
        long fileId = 101,
        string release = ReleaseName,
        bool sharedReference = false) =>
        new(providerId)
        {
            ApiKey = SentinelKey,
            FileId = fileId,
            Release = release,
            FileReference = sharedReference ? SharedReference : $"file-reference-{providerId}",
        };

    private static StandIn MissingKey(string providerId) => new(providerId) { ApiKey = string.Empty };

    private static StandIn Unsafe(string providerId) =>
        new(providerId) { ApiKey = SentinelKey, BaseUrl = "http://api.invalid/" };

    private static async Task<HttpResponseMessage> PostDownloadAsync(HttpClient client, string candidateId) =>
        await client.PostAsync(
            $"/api/movies/{KnownId}/subtitles/download",
            new StringContent(
                JsonSerializer.Serialize(new Dictionary<string, string?> { ["candidateId"] = candidateId }),
                System.Text.Encoding.UTF8,
                "application/json"),
            TestContext.Current.CancellationToken);

    private static async Task AssertDownloadProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedReason)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expectedStatus, body);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        problem.GetProperty("status").GetInt32().ShouldBe((int)expectedStatus);
        problem.GetProperty("reason").GetString().ShouldBe(expectedReason);
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        problem.TryGetProperty("providers", out _).ShouldBeFalse();
        body.ShouldNotContain(SentinelKey);
        body.ShouldNotContain("stackTrace");
    }

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-subtitle-binding-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            var movie = Path.Combine(Root, MovieFolder);
            Directory.CreateDirectory(movie);
            File.WriteAllBytes(Path.Combine(movie, PrimaryFileName), new byte[MovieHash.MinimumEligibleLength * 2]);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed class StandIn(string providerId) : ISubtitleProvider
    {
        public string ProviderId { get; } = providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => SubtitleSearchCapabilities.All;

        public string ApiKey { get; init; } = SentinelKey;

        public string BaseUrl { get; init; } = "https://api.invalid/";

        public long FileId { get; init; } = 101;

        public string Release { get; init; } = ReleaseName;

        public string FileReference { get; init; } = "file-reference";

        public int SearchCalls { get; private set; }

        public int DownloadCalls { get; private set; }

        public SubtitleCandidate? LastCandidate { get; private set; }

        public Task<SubtitleSearchResult> SearchAsync(
            SubtitleSearch search,
            CancellationToken cancellationToken)
        {
            SearchCalls++;
            return Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(FileId, "en", 5, false, Release)
                    {
                        ProviderId = ProviderId,
                        FileReference = FileReference,
                    },
                    new SubtitleCandidate(FileId + 1, "en", 3, false, Release + " second")
                    {
                        ProviderId = ProviderId,
                        FileReference = FileReference + "-second",
                    },
                ],
                new SubtitleQuota(9, null)));
        }

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken)
        {
            DownloadCalls++;
            LastCandidate = candidate;
            return Task.FromResult(new SubtitleDownload(SidecarPayload, new SubtitleQuota(8, null)));
        }
    }
}
