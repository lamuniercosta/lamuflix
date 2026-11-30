using System;
using System.Collections.Concurrent;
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
public sealed class SubtitleSearchAggregationEndpointTests(ApiHostFactory factory) : IDisposable
{
    private const int KnownId = 21;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string ProblemDetailsJson = "application/problem+json";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly TemporaryLibrary library = new();

    public void Dispose() => library.Dispose();

    [Fact]
    public async Task OneProvider_LegacyEnvelopeIsPreservedWithAdditiveFields()
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        alpha.OnSearch = (_, _) => Task.FromResult(new SubtitleSearchResult(
            [new SubtitleCandidate(71, "en", 9, true, "Heat.1995.1080p-GROUP")
            {
                ProviderId = string.Empty,
                FileReference = "server-owned-reference",
            }],
            new SubtitleQuota(17, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero))));
        await using var host = CreateHost(alpha);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha);

        // assert
        var root = document.RootElement;
        var candidate = root.GetProperty("candidates")[0];
        candidate.GetProperty("providerId").GetString().ShouldBe("OpenSubtitles");
        candidate.GetProperty("matchPercent").GetInt32().ShouldBe(100);
        candidate.GetProperty("downloadCount").GetInt32().ShouldBe(9);
        candidate.ToString().ShouldNotContain("server-owned-reference");
        root.GetProperty("quota").GetProperty("remainingDownloads").GetInt32().ShouldBe(17);
        root.GetProperty("downloadAvailability").GetProperty("enabled").GetBoolean().ShouldBeTrue();
        root.GetProperty("downloadAvailability").GetProperty("reason").GetString().ShouldBeEmpty();
        AssertProviders(root, ("OpenSubtitles", "ok", "ok"));
    }

    [Fact]
    public async Task OneProvider_ReadOnlyLibraryProjectionIsUnchanged()
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        await using var host = CreateHost([alpha], saveEnabled: false);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha);

        // assert
        var availability = document.RootElement.GetProperty("downloadAvailability");
        availability.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        availability.GetProperty("reason").GetString().ShouldBe("read_only_library");
    }

    [Fact]
    public async Task OneProvider_ZeroCandidatesProjectsUnknownQuotaAndEmptyReason()
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        await using var host = CreateHost(alpha);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha);

        // assert
        var root = document.RootElement;
        root.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        root.GetProperty("quota").GetProperty("remainingDownloads").ValueKind.ShouldBe(JsonValueKind.Null);
        AssertProviders(root, ("OpenSubtitles", "ok", "empty"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task OneProvider_LegacyNon200SettlementsKeepStatusReasonAndCarryProviders(int scenario)
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        alpha.OnSearch = (_, _) => scenario switch
        {
            0 => Task.FromException<SubtitleSearchResult>(new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12))),
            1 => Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
            _ => Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()),
        };
        await using var host = CreateHost(alpha);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        var expectedStatus = scenario switch
        {
            0 => HttpStatusCode.TooManyRequests,
            1 => HttpStatusCode.BadGateway,
            _ => HttpStatusCode.GatewayTimeout,
        };
        var expectedReason = scenario switch
        {
            0 => "search_rate_limited",
            1 => "provider_unavailable",
            _ => "provider_timeout",
        };
        response.StatusCode.ShouldBe(expectedStatus, body);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("reason").GetString().ShouldBe(expectedReason);
        AssertProviders(document.RootElement, ("OpenSubtitles",
            scenario == 0 ? "quota" : scenario == 1 ? "failed" : "timeout",
            expectedReason));
    }

    [Fact]
    public async Task TwoProviders_FanOutConcurrentlyAndMergeWithFirstUsableQuota()
    {
        // arrange
        var arrived = new[]
        {
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        var beta = Usable("Beta");
        beta.OnSearch = async (_, token) =>
        {
            arrived[0].TrySetResult();
            await arrived[1].Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            return CandidateResult(1, "Beta.1995.1080p-GROUP", new SubtitleQuota(3, null));
        };
        var alpha = Usable("Alpha");
        alpha.OnSearch = async (_, token) =>
        {
            arrived[1].TrySetResult();
            await arrived[0].Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            return CandidateResult(2, "Alpha.1995.1080p-GROUP", new SubtitleQuota(29, null));
        };
        await using var host = CreateHost([alpha, beta], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        alpha.Calls.ShouldBe(1);
        beta.Calls.ShouldBe(1);
        document.RootElement.GetProperty("candidates").EnumerateArray()
            .Select(candidate => candidate.GetProperty("providerId").GetString()).ShouldBe(["Alpha", "Beta"]);
        document.RootElement.GetProperty("quota").GetProperty("remainingDownloads").GetInt32().ShouldBe(29);
        AssertProviders(document.RootElement, ("Alpha", "ok", "ok"), ("Beta", "ok", "ok"));
    }

    [Fact]
    public async Task OneUsableWithDisabledSibling_Returns200WithOrderedOffRow()
    {
        // arrange
        var alpha = Usable("Alpha");
        var beta = new StandIn("Beta") { Enabled = false };
        await using var host = CreateHost([alpha, beta], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        AssertProviders(document.RootElement, ("Alpha", "ok", "empty"), ("Beta", "off", "off"));
        beta.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task OneUsableWithUnsafeSibling_Returns200WithOrderedUnusableRow()
    {
        // arrange
        var alpha = Usable("Alpha");
        var beta = Usable("Beta");
        beta.BaseUrl = "http://127.0.0.1:59999/";
        await using var host = CreateHost([alpha, beta], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        AssertProviders(document.RootElement,
            ("Alpha", "ok", "empty"), ("Beta", "unusable", "unsafe_base_url"));
        beta.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AllUnusable_Returns409WithOrderedClassifiedRowsAndZeroCalls()
    {
        // arrange
        var alpha = new StandIn("Alpha") { Enabled = false };
        var beta = Usable("Beta");
        beta.ApiKey = string.Empty;
        var gamma = Usable("Gamma");
        gamma.BaseUrl = "http://127.0.0.1:59999/";
        await using var host = CreateHost([alpha, beta, gamma], order: ["Gamma", "Beta", "Alpha"]);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("reason").GetString().ShouldBe("provider_not_configured");
        document.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        AssertProviders(document.RootElement,
            ("Gamma", "unusable", "unsafe_base_url"),
            ("Beta", "off", "provider_not_configured"),
            ("Alpha", "off", "off"));
        alpha.Calls.ShouldBe(0);
        beta.Calls.ShouldBe(0);
        gamma.Calls.ShouldBe(0);
        foreach (var row in document.RootElement.GetProperty("providers").EnumerateArray())
        {
            row.GetProperty("quota").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task SoleMissingKeyProvider_Returns409WithoutAnyProviderCall()
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        alpha.ApiKey = string.Empty;
        await using var host = CreateHost(alpha);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        using var document = JsonDocument.Parse(body);
        AssertProviders(document.RootElement, ("OpenSubtitles", "off", "provider_not_configured"));
        alpha.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task MultiUsableWithZeroCandidates_Returns200WithSettledRows()
    {
        // arrange
        var alpha = Usable("Alpha");
        var beta = Usable("Beta");
        await using var host = CreateHost([alpha, beta], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        AssertProviders(document.RootElement, ("Alpha", "ok", "empty"), ("Beta", "ok", "empty"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task SimultaneousPreIoFaults_UseFirstMatchingPrecedence(int scenario)
    {
        // arrange
        var alpha = Usable("Alpha");
        var beta = Usable("Beta");
        if (scenario == 0)
        {
            alpha.Enabled = false;
        }
        alpha.ApiKey = string.Empty;
        if (scenario is 0 or 1)
        {
            alpha.BaseUrl = "http://127.0.0.1:59999/";
        }
        if (scenario == 2)
        {
            alpha.RequestTimeout = TimeSpan.Zero;
            alpha.MinimumRequestGap = TimeSpan.FromSeconds(-1);
        }
        await using var host = CreateHost([alpha, beta], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        var expected = scenario switch
        {
            0 => ("off", "off"),
            1 => ("unusable", "unsafe_base_url"),
            _ => ("off", "provider_not_configured"),
        };
        AssertProviders(document.RootElement, ("Alpha", expected.Item1, expected.Item2), ("Beta", "ok", "empty"));
        alpha.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData("xx-YY", "invalid_request")]
    [InlineData(null, "movie_not_found")]
    public async Task RequestLevelErrors_OmitTheProvidersExtension(string? language, string expectedReason)
    {
        // arrange
        var alpha = Usable("OpenSubtitles");
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>())
            .Returns(language is null ? (MovieDetails?)null : KnownDetails(false));
        await using var host = CreateHost([alpha], configureCatalog: false);
        using var client = host.CreateClient();

        // act
        var route = language is null
            ? $"/api/movies/{KnownId}/subtitles/search?language=en"
            : $"/api/movies/{KnownId}/subtitles/search?language={language}";
        var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(language is null ? HttpStatusCode.NotFound : HttpStatusCode.BadRequest, body);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.GetProperty("reason").GetString().ShouldBe(expectedReason);
        root.TryGetProperty("providers", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task UsabilityFreeze_OnlyConfigUsableProviderSettlesWithNamedOutcome(int settlement)
    {
        // arrange
        var alpha = Usable("Alpha");
        alpha.Capabilities = settlement == 3
            ? [SubtitleSearchInputKind.ImdbId]
            : SubtitleSearchCapabilities.All;
        alpha.OnSearch = (_, _) => settlement switch
        {
            0 => Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()),
            1 => Task.FromException<SubtitleSearchResult>(new SubtitleQuotaExceededException(TimeSpan.FromSeconds(3))),
            2 => Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
            _ => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)),
        };
        var beta = new StandIn("Beta") { Enabled = false };
        await using var host = CreateHost(
            [alpha, beta],
            order: ["Alpha", "Beta"],
            withIdentifiers: settlement != 3);
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client, alpha, beta);

        // assert
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        var expected = settlement switch
        {
            0 => ("timeout", "provider_timeout"),
            1 => ("quota", "search_rate_limited"),
            2 => ("failed", "provider_unavailable"),
            _ => ("failed", "no_search_input"),
        };
        AssertProviders(document.RootElement,
            ("Alpha", expected.Item1, expected.Item2), ("Beta", "off", "off"));
    }

    private static SubtitleSearchResult CandidateResult(long fileId, string release, SubtitleQuota quota) =>
        new([new SubtitleCandidate(fileId, "en", 5, false, release)], quota);

    private static StandIn Usable(string providerId) => new(providerId);

    private static string SearchRoute() => $"/api/movies/{KnownId}/subtitles/search?language=en";

    private static async Task<JsonDocument> SearchAsync(
        HttpClient client,
        params StandIn[] providers)
    {
        var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body);
    }

    private static void AssertProviders(
        JsonElement root,
        params (string ProviderId, string State, string Reason)[] expected)
    {
        var rows = root.GetProperty("providers").EnumerateArray().ToArray();
        rows.Length.ShouldBe(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            rows[index].GetProperty("providerId").GetString().ShouldBe(expected[index].ProviderId);
            rows[index].GetProperty("state").GetString().ShouldBe(expected[index].State);
            rows[index].GetProperty("reason").GetString().ShouldBe(expected[index].Reason);
        }
    }

    private WebApplicationFactory<Program> CreateHost(
        StandIn provider,
        bool saveEnabled = true) =>
        CreateHost([provider], saveEnabled: saveEnabled);

    private WebApplicationFactory<Program> CreateHost(
        IEnumerable<StandIn> providers,
        bool saveEnabled = true,
        IReadOnlyList<string>? order = null,
        bool withIdentifiers = false,
        bool configureCatalog = true) =>
        factory.WithWebHostBuilder(builder =>
        {
            var registered = providers.ToArray();
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Features:LocalPlay"] = "false",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = library.Root,
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] =
                    saveEnabled ? "true" : "false",
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
            };
            var providerOrder = order ?? [.. registered.Select(provider => provider.ProviderId)];
            for (var index = 0; index < providerOrder.Count; index++)
            {
                settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:{index}"] =
                    providerOrder[index];
            }

            foreach (var provider in registered)
            {
                var section = $"{SubtitlesOptions.SectionName}:{provider.ProviderId}";
                settings[$"{section}:{nameof(SubtitleProviderOptions.Enabled)}"] =
                    provider.Enabled ? "true" : "false";
                settings[$"{section}:{nameof(SubtitleProviderOptions.ApiKey)}"] = provider.ApiKey;
                settings[$"{section}:{nameof(SubtitleProviderOptions.UserAgent)}"] = "LamuFlix/test";
                settings[$"{section}:{nameof(SubtitleProviderOptions.BaseUrl)}"] = provider.BaseUrl;
                settings[$"{section}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)}:0"] = "dl.invalid";
                settings[$"{section}:{nameof(SubtitleProviderOptions.DownloadLinkHost)}"] = "dl.invalid";
                settings[$"{section}:{nameof(SubtitleProviderOptions.MaxDownloadBytes)}"] = "65536";
                settings[$"{section}:{nameof(SubtitleProviderOptions.RequestTimeout)}"] =
                    provider.RequestTimeout.ToString("c", CultureInfo.InvariantCulture);
                settings[$"{section}:{nameof(SubtitleProviderOptions.MinimumRequestGap)}"] =
                    provider.MinimumRequestGap.ToString("c", CultureInfo.InvariantCulture);
            }

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISubtitleProvider>();
                services.AddSingleton<IMovieCatalog>(catalog);
                foreach (var provider in registered)
                {
                    services.AddSingleton<ISubtitleProvider>(provider);
                }
            });

            if (configureCatalog)
            {
                CatalogReturns(withIdentifiers);
            }
        });

    private void CatalogReturns(bool withIdentifiers) =>
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>())
            .Returns(KnownDetails(withIdentifiers));

    private static MovieDetails KnownDetails(bool withIdentifiers) =>
        new(
            new MovieId(KnownId),
            "Heat",
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            withIdentifiers
                ? new MovieMetadata("Heat", imdbId: new ImdbId("tt0133093"), tmdbId: 119)
                : null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched);

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-subtitle-aggregation-" + Guid.NewGuid().ToString("N"));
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

        public IReadOnlyList<SubtitleSearchInputKind> Capabilities { get; set; } = SubtitleSearchCapabilities.All;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => Capabilities;

        public bool Enabled { get; set; } = true;

        public string ApiKey { get; set; } = "sentinel-key";

        public string BaseUrl { get; set; } = "https://api.invalid/";

        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

        public TimeSpan MinimumRequestGap { get; set; } = TimeSpan.Zero;

        private int calls;

        public int Calls => Volatile.Read(ref calls);

        public Func<SubtitleSearch, CancellationToken, Task<SubtitleSearchResult>> OnSearch { get; set; } =
            (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return OnSearch(search, cancellationToken);
        }

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }
}
