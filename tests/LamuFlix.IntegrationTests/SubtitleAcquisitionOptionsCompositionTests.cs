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
using LamuFlix.Infrastructure.Adapters;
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

public sealed class SubtitleAcquisitionOptionsCompositionTests(ApiHostFactory factory)
    : IClassFixture<ApiHostFactory>, IDisposable
{
    private const int KnownId = 21;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly TemporaryLibrary library = new();

    public void Dispose() => library.Dispose();

    [Fact]
    public void StartedComposition_BindsSaveEnabledFalseWithEmptyPreferences()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var subtitles = scope.ServiceProvider.GetRequiredService<IOptions<SubtitlesOptions>>().Value;

        // assert
        subtitles.SaveEnabled.ShouldBeFalse();
        subtitles.PreferredLanguages.ShouldBeEmpty();
    }

    [Fact]
    public void StartedComposition_SurfacesUnconfiguredAcquisitionAsAPrepareTimeFailureNotAStartupFailure()
    {
        // arrange
        using var unconfigured = new ApiHostFactory(retainSweeper: false, additionalSettings: new Dictionary<string, string?>
        {
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.ApiKey)}"] = string.Empty,
        });
        using var scope = unconfigured.Services.CreateScope();

        // act
        var exception = Should.Throw<OptionsValidationException>(
            () => scope.ServiceProvider.GetRequiredService<IOptions<SubtitleProviderOptions>>().Value);

        // assert
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.ApiKey));
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.MaxDownloadBytes));
        exception.Message.ShouldContain(nameof(SubtitleProviderOptions.RequestTimeout));
    }

    [Fact]
    public void StartedComposition_RegistersTheSubtitleProviderAdapterWithoutOpeningAcquisitionOptions()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var providers = scope.ServiceProvider.GetServices<ISubtitleProvider>().ToArray();
        var options = scope.ServiceProvider.GetService<IOptions<SubtitleProviderOptions>>();

        // assert
        providers.ShouldContain(provider => provider is OpenSubtitlesSubtitleProvider);
        providers.ShouldContain(provider => provider is SubDlSubtitleProvider);
        options.ShouldNotBeNull();
    }

    [Fact]
    public void StartedComposition_RegistersAcquisitionValidatorsButNoStartupValidator()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var subtitlesValidators = scope.ServiceProvider.GetServices<IValidateOptions<SubtitlesOptions>>();
        var providerValidators = scope.ServiceProvider.GetServices<IValidateOptions<SubtitleProviderOptions>>();
        var startupValidators = scope.ServiceProvider.GetServices<IStartupValidator>().ToArray();

        // assert
        subtitlesValidators.ShouldContain(validator => validator is SubtitlesOptionsValidator);
        providerValidators.ShouldContain(validator => validator is SubtitleProviderOptionsValidator);
        startupValidators.ShouldNotContain(validator =>
            (validator.GetType().FullName ?? string.Empty).Contains("Subtitle", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unsafe_base_url_marks_the_provider_unusable_and_keeps_the_host_running()
    {
        // arrange
        await using var host = new ApiHostFactory(
            retainSweeper: false,
            retainHealthChecks: true,
            additionalSettings: new Dictionary<string, string?>
            {
                [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.BaseUrl)}"] =
                    "http://127.0.0.1:59999/",
            });
        using var scope = host.Services.CreateScope();
        var lookup = scope.ServiceProvider.GetRequiredService<SubtitleProviderLookup>();
        using var client = host.CreateClient();

        // act
        lookup.TryGet(OpenSubtitlesSubtitleProvider.ProviderName, out var registration).ShouldBeTrue();
        var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        // assert
        registration.Availability.State.ShouldBe(SubtitleProviderState.Unusable);
        registration.Availability.Reason.ShouldBe(SubtitleProviderReason.UnsafeBaseUrl);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MissingOrBlankBaseUrl_IsOffNotConfiguredWithZeroRequestsWhileUsableSiblingReturns200(string baseUrl)
    {
        // arrange
        var unconfigured = Usable("Alpha");
        unconfigured.BaseUrl = baseUrl;
        var sibling = Usable("Beta");
        await using var host = CreateHost([unconfigured, sibling], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        lookup.TryGet("Alpha", out var alpha).ShouldBeTrue();
        using var document = await SearchAsync(client);

        // assert
        (alpha.Availability.State, alpha.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured));
        AssertProviders(document.RootElement,
            ("Alpha", "off", "provider_not_configured"),
            ("Beta", "ok", "empty"));
        unconfigured.SearchCalls.ShouldBe(0);
        sibling.SearchCalls.ShouldBe(1);
    }

    [Fact]
    public void StartedComposition_RegistersTheLinkHostRefusalsAsOneProcessWideInstance()
    {
        // arrange
        using var scope = factory.Services.CreateScope();

        // act
        var root = factory.Services.GetRequiredService<SubtitleLinkHostRefusals>();
        var again = factory.Services.GetRequiredService<SubtitleLinkHostRefusals>();
        var scoped = scope.ServiceProvider.GetRequiredService<SubtitleLinkHostRefusals>();

        // assert
        again.ShouldBeSameAs(root);
        scoped.ShouldBeSameAs(root);
    }

    [Fact]
    public void ComposedLookup_OrdersRegisteredProvidersAndIgnoresUnknownOrDuplicateOrderNames()
    {
        // arrange
        var logs = new CaptureLog();
        using var host = CreateHost(
            [Usable("Alpha"), Usable("Beta"), Usable("Gamma")],
            order: ["Gamma", "Missing", "Beta", "Beta", "Alpha"],
            logs: logs);

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        var ids = lookup.Providers.Select(provider => provider.ProviderId).ToArray();

        // assert
        ids.ShouldBe(["Gamma", "Beta", "Alpha"]);
        logs.Messages.ShouldContain(message =>
            message.Contains("unknown_provider_order", StringComparison.Ordinal)
            && message.Contains("Missing", StringComparison.Ordinal));
        logs.Messages.ShouldContain(message =>
            message.Contains("duplicate_provider_order", StringComparison.Ordinal)
            && message.Contains("Beta", StringComparison.Ordinal));
    }

    [Fact]
    public void ComposedLookup_AppendsProvidersOmittedFromOrderInRegistrationOrder()
    {
        // arrange
        using var host = CreateHost(
            [Usable("Alpha"), Usable("Beta"), Usable("Gamma")],
            order: ["Gamma"]);

        // act
        var ids = host.Services.GetRequiredService<SubtitleProviderLookup>()
            .Providers.Select(provider => provider.ProviderId).ToArray();

        // assert
        ids.ShouldBe(["Gamma", "Alpha", "Beta"]);
    }

    [Fact]
    public void ComposedLookup_ClassifiesEnabledDisabledAndUnconfiguredProvidersFromSettings()
    {
        // arrange
        var disabled = Usable("Alpha");
        disabled.Enabled = false;
        var missingKey = Usable("Beta");
        missingKey.ApiKey = string.Empty;
        using var host = CreateHost([disabled, missingKey, Usable("Gamma")]);

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        lookup.TryGet("Alpha", out var alpha).ShouldBeTrue();
        lookup.TryGet("Beta", out var beta).ShouldBeTrue();
        lookup.TryGet("Gamma", out var gamma).ShouldBeTrue();

        // assert
        (alpha.Availability.State, alpha.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Off, SubtitleProviderReason.Off));
        (beta.Availability.State, beta.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured));
        (gamma.Availability.State, gamma.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Ok, SubtitleProviderReason.Ok));
        alpha.Availability.IsUsable.ShouldBeFalse();
        beta.Availability.IsUsable.ShouldBeFalse();
        gamma.Availability.IsUsable.ShouldBeTrue();
    }

    [Fact]
    public async Task ComposedLookup_SpacingUsesOneHostLifetimeInstanceAndHonoursCancellation()
    {
        // arrange
        var timestamps = new ConcurrentQueue<DateTimeOffset>();
        var alpha = Usable("Alpha", minimumRequestGap: TimeSpan.FromMilliseconds(200));
        alpha.OnSearch = (_, _) =>
        {
            timestamps.Enqueue(TimeProvider.System.GetUtcNow());
            return Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        };
        await using var host = CreateHost([alpha, Usable("Beta")], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        await Task.WhenAll(SearchAsync(client), SearchAsync(client));

        // assert
        timestamps.Count.ShouldBe(2);
        var ordered = timestamps.Order().ToArray();
        (ordered[1] - ordered[0]).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(150));
        var root = host.Services.GetRequiredService<SubtitleProviderLookup>();
        using var scope = host.Services.CreateScope();
        var scoped = scope.ServiceProvider.GetRequiredService<SubtitleProviderLookup>();
        scoped.ShouldBeSameAs(root);
        scoped.TryGet("Alpha", out var fromScope).ShouldBeTrue();
        root.TryGet("Alpha", out var fromRoot).ShouldBeTrue();
        fromScope.ShouldBeSameAs(fromRoot);
        var outcome = new SubtitleProviderOutcome("Alpha", SubtitleProviderState.Ok, SubtitleProviderReason.Ok);
        scoped.Observe("Alpha", outcome);
        root.LastObservation("Alpha")?.Outcome.ShouldBe(outcome);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(
            async () => await root.ReserveAsync("Alpha", cancelled.Token));
    }

    [Fact]
    public async Task InvalidTimingProviderIsOffWithZeroCallsAndUsableSiblingStillSettles200()
    {
        // arrange
        var invalid = Usable(
            "Alpha",
            requestTimeout: TimeSpan.Zero,
            minimumRequestGap: TimeSpan.FromMilliseconds(-1));
        var sibling = Usable("Beta");
        await using var host = CreateHost([invalid, sibling], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        lookup.TryGet("Alpha", out var alpha).ShouldBeTrue();
        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var tracks = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles", TestContext.Current.CancellationToken);
        using var document = await SearchAsync(client);

        // assert
        (alpha.Availability.State, alpha.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured));
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        tracks.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertProviders(document.RootElement,
            ("Alpha", "off", "provider_not_configured"),
            ("Beta", "ok", "empty"));
        invalid.SearchCalls.ShouldBe(0);
        sibling.SearchCalls.ShouldBe(1);
    }

    [Fact]
    public async Task MissingKeyProviderIsOffWithZeroRequestsWhileUsableSiblingReturns200()
    {
        // arrange
        var missingKey = Usable("Alpha");
        missingKey.ApiKey = string.Empty;
        var sibling = Usable("Beta");
        await using var host = CreateHost([missingKey, sibling], order: ["Alpha", "Beta"]);
        using var client = host.CreateClient();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        lookup.TryGet("Alpha", out var alpha).ShouldBeTrue();
        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var tracks = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles", TestContext.Current.CancellationToken);
        using var document = await SearchAsync(client);

        // assert
        (alpha.Availability.State, alpha.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured));
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        tracks.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertProviders(document.RootElement,
            ("Alpha", "off", "provider_not_configured"),
            ("Beta", "ok", "empty"));
        missingKey.SearchCalls.ShouldBe(0);
        sibling.SearchCalls.ShouldBe(1);
        document.RootElement.GetRawText().ShouldNotContain("sentinel-key");
    }

    private static StandIn Usable(
        string providerId,
        TimeSpan? requestTimeout = null,
        TimeSpan? minimumRequestGap = null) =>
        new(providerId)
        {
            ApiKey = "sentinel-key",
            DeclaredCapabilities = [SubtitleSearchInputKind.MovieHash],
            RequestTimeout = requestTimeout ?? TimeSpan.FromSeconds(5),
            MinimumRequestGap = minimumRequestGap ?? TimeSpan.Zero,
        };

    private WebApplicationFactory<Program> CreateHost(
        IReadOnlyList<StandIn> providers,
        IReadOnlyList<string>? order = null,
        CaptureLog? logs = null)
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
                ["Features:LocalPlay"] = "false",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = library.Root,
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
                [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
            };
            var providerOrder = order ?? [.. providers.Select(provider => provider.ProviderId)];
            for (var index = 0; index < providerOrder.Count; index++)
            {
                settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:{index}"] =
                    providerOrder[index];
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
                settings[$"{section}:{nameof(SubtitleProviderOptions.MinimumRequestGap)}"] =
                    provider.MinimumRequestGap.ToString("c", CultureInfo.InvariantCulture);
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

                if (logs is not null)
                {
                    services.RemoveAll<ILoggerFactory>();
                    services.AddSingleton<ILoggerFactory>(_ => new LoggerFactory([new CaptureLoggerProvider(logs)]));
                }
            });
        });
    }

    private static async Task<JsonDocument> SearchAsync(HttpClient client)
    {
        var response = await client.GetAsync(
            $"/api/movies/{KnownId}/subtitles/search?language=en",
            TestContext.Current.CancellationToken);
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

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-subtitle-composition-" + Guid.NewGuid().ToString("N"));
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

        public string ProviderId { get; } = providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities { get; set; } =
            SubtitleSearchCapabilities.All;

        public bool Enabled { get; set; } = true;

        public string ApiKey { get; set; } = "sentinel-key";

        public string BaseUrl { get; set; } = "https://api.invalid/";

        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

        public TimeSpan MinimumRequestGap { get; set; } = TimeSpan.Zero;

        public int SearchCalls => Volatile.Read(ref searchCalls);

        public Func<SubtitleSearch, CancellationToken, Task<SubtitleSearchResult>> OnSearch { get; set; } =
            (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref searchCalls);
            return OnSearch(search, cancellationToken);
        }

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }

    private sealed class CaptureLog
    {
        private readonly ConcurrentQueue<string> entries = new();

        public IReadOnlyList<string> Messages => [.. entries];

        public void Add(string message) => entries.Enqueue(message);
    }

    private sealed class CaptureLoggerProvider(CaptureLog log) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(log, categoryName);

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger(CaptureLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (category.EndsWith("SubtitleProviderLookup", StringComparison.Ordinal))
            {
                log.Add(formatter(state, exception));
            }
        }
    }
}
