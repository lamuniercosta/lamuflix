using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(SubtitleEndpointCollection))]
public sealed class SubtitleProviderHealthTests(ApiHostFactory factory) : IDisposable
{
    private const int KnownId = 21;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string SentinelKey = "sentinel-subtitle-key";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly TemporaryLibrary library = new();

    public void Dispose() => library.Dispose();

    [Fact]
    public async Task FreshHost_HealthRowsAreUnobservedInConfiguredOrderWithoutProviderCalls()
    {
        // arrange
        var alpha = NewStandIn("Alpha");
        var beta = NewStandIn("Beta");
        beta.Enabled = false;
        await using var host = CreateHost([alpha, beta], ["Beta", "Alpha"]);
        var healthCheck = HealthCheck(host);
        using var client = host.CreateClient();

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        var rows = Rows(result);
        rows.Select(row => row[SubtitleProviderHealthCheck.ProviderIdKey]).ShouldBe(["Beta", "Alpha"]);
        rows[0][SubtitleProviderHealthCheck.EnabledKey].ShouldBe(false);
        rows[1][SubtitleProviderHealthCheck.EnabledKey].ShouldBe(true);
        rows.ShouldAllBe(row =>
            Equals(row[SubtitleProviderHealthCheck.LastStateKey], SubtitleProviderHealthCheck.UnobservedCode)
            && Equals(row[SubtitleProviderHealthCheck.LastReasonKey], SubtitleProviderHealthCheck.UnobservedCode));
        alpha.SearchCalls.ShouldBe(0);
        beta.SearchCalls.ShouldBe(0);
        alpha.DownloadCalls.ShouldBe(0);
        beta.DownloadCalls.ShouldBe(0);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        ready.StatusCode.ShouldBe(HttpStatusCode.OK);
        Serialized(result).ShouldNotContain(SentinelKey);
    }

    [Fact]
    public async Task SearchAndHealth_ShareHostLifetimeObservationsAndLastRecordedOutcomeWins()
    {
        // arrange
        var alpha = NewStandIn("Alpha");
        var beta = NewStandIn("Beta");
        await using var host = CreateHost([alpha, beta], ["Alpha", "Beta"]);
        using var client = host.CreateClient();
        var healthCheck = HealthCheck(host);
        var rootLookup = host.Services.GetRequiredService<SubtitleProviderLookup>();

        // act
        using var search = await SearchAsync(client);
        var beforeSecondObservation = Rows(await healthCheck.CheckHealthAsync(
            new HealthCheckContext(), TestContext.Current.CancellationToken));
        using var scope = host.Services.CreateScope();
        var scopedLookup = scope.ServiceProvider.GetRequiredService<SubtitleProviderLookup>();
        scopedLookup.ShouldBeSameAs(rootLookup);
        scopedLookup.Observe(
            "Beta",
            new SubtitleProviderOutcome("Beta", SubtitleProviderState.Timeout, SubtitleProviderReason.ProviderTimeout));
        var secondHealth = await healthCheck.CheckHealthAsync(
            new HealthCheckContext(), TestContext.Current.CancellationToken);
        var afterSecondObservation = Rows(secondHealth);
        var callsBeforeHealthOnlyRead = beta.SearchCalls;
        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var tracks = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles", TestContext.Current.CancellationToken);

        // assert
        beforeSecondObservation.Select(row => row[SubtitleProviderHealthCheck.LastStateKey]).ShouldBe(["ok", "ok"]);
        beforeSecondObservation.Select(row => row[SubtitleProviderHealthCheck.LastReasonKey]).ShouldBe(["empty", "empty"]);
        afterSecondObservation[0][SubtitleProviderHealthCheck.LastStateKey].ShouldBe("ok");
        afterSecondObservation[1][SubtitleProviderHealthCheck.LastStateKey].ShouldBe("timeout");
        afterSecondObservation[1][SubtitleProviderHealthCheck.LastReasonKey].ShouldBe("provider_timeout");
        afterSecondObservation[1][SubtitleProviderHealthCheck.LastObservedAtUtcKey].ShouldNotBeNull();
        secondHealth.Status.ShouldBe(HealthStatus.Healthy);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        tracks.StatusCode.ShouldBe(HttpStatusCode.OK);
        beta.SearchCalls.ShouldBe(callsBeforeHealthOnlyRead);
        beta.DownloadCalls.ShouldBe(0);
        Serialized(await healthCheck.CheckHealthAsync(
            new HealthCheckContext(), TestContext.Current.CancellationToken)).ShouldNotContain(SentinelKey);
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object>> Rows(HealthCheckResult result) =>
        (IReadOnlyList<IReadOnlyDictionary<string, object>>)result.Data[SubtitleProviderHealthCheck.ProvidersDataKey];

    private static string Serialized(HealthCheckResult result) =>
        string.Join('|', result.Data.Select(entry => $"{entry.Key}={entry.Value}"));

    private static SubtitleProviderHealthCheck HealthCheck(WebApplicationFactory<Program> host) =>
        ActivatorUtilities.CreateInstance<SubtitleProviderHealthCheck>(host.Services);

    private static StandIn NewStandIn(string providerId) =>
        new(providerId)
        {
            ApiKey = SentinelKey,
            DeclaredCapabilities = [SubtitleSearchInputKind.MovieHash],
            RequestTimeout = TimeSpan.FromSeconds(5),
        };

    private WebApplicationFactory<Program> CreateHost(
        IReadOnlyList<StandIn> providers,
        IReadOnlyList<string> order)
    {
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

        return factory.WithWebHostBuilder(builder =>
        {
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = library.Root,
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
            };
            for (var index = 0; index < order.Count; index++)
            {
                settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:{index}"] = order[index];
            }

            foreach (var provider in providers)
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
                settings[$"{section}:{nameof(SubtitleProviderOptions.MinimumRequestGap)}"] = "00:00:00";
            }

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings));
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
    }

    private static async Task<HttpResponseMessage> SearchAsync(HttpClient client)
    {
        var response = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles/search?language=en",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return response;
    }

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-subtitle-health-" + Guid.NewGuid().ToString("N"));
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
        private int searchCalls;
        private int downloadCalls;

        public string ProviderId { get; } = providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities { get; set; } =
            SubtitleSearchCapabilities.All;

        public bool Enabled { get; set; } = true;

        public string ApiKey { get; set; } = SentinelKey;

        public string BaseUrl { get; set; } = "https://api.invalid/";

        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

        public int SearchCalls => Volatile.Read(ref searchCalls);

        public int DownloadCalls => Volatile.Read(ref downloadCalls);

        public Func<SubtitleSearch, CancellationToken, Task<SubtitleSearchResult>> OnSearch { get; set; } =
            (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref searchCalls);
            return OnSearch(search, cancellationToken);
        }

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref downloadCalls);
            return Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
        }
    }
}
