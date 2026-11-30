using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SearchSubtitlesAggregationTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly ILibraryFileReader reader = Substitute.For<ILibraryFileReader>();
    private readonly StubProvider fallbackProvider = new("OpenSubtitles", SubtitleSearchCapabilities.All);

    [Fact]
    public async Task MissingEarlierIdentifier_WithLaterAvailableInput_SkipsAndTriesNext()
    {
        // arrange
        var alpha = new StubProvider("Alpha",
            [SubtitleSearchInputKind.ImdbId, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(1);
        alpha.Searches[0].ImdbId.ShouldBeNull();
        alpha.Searches[0].Title.ShouldBe("Heat");
        result.ProviderOutcomes.Single().Reason.ShouldBe(SubtitleProviderReason.Empty);
    }

    [Fact]
    public async Task NoFormableInput_FailsProviderLocallyWithoutUpstreamIo()
    {
        // arrange
        var alpha = new StubProvider("Alpha",
            [SubtitleSearchInputKind.ImdbId, SubtitleSearchInputKind.TmdbId]);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.ShouldBeEmpty();
        var outcome = result.ProviderOutcomes.Single();
        outcome.State.ShouldBe(SubtitleProviderState.Failed);
        outcome.Reason.ShouldBe(SubtitleProviderReason.NoSearchInput);
    }

    [Fact]
    public async Task CapabilityPriority_AdvancesOnlyAfterASuccessfulEmptySearch()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash) && search.ImdbId is null
                    ? [new SubtitleCandidate(1, "en", 1, false, "Heat.1995.1080p-GROUP")]
                    : [],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(3);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[1].ImdbId.ShouldBe("tt0133093");
        alpha.Searches[2].TmdbId.ShouldBe(119);
        result.ProviderOutcomes.Single().Reason.ShouldBe(SubtitleProviderReason.Ok);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAndTimeout_StopTheProviderWithoutFurtherFallback(bool timeout)
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => timeout
                ? Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException())
                : Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha, beta));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(1);
        var outcome = result.ProviderOutcomes.Single(row => row.ProviderId == "Alpha");
        outcome.State.ShouldBe(timeout ? SubtitleProviderState.Timeout : SubtitleProviderState.Failed);
        outcome.Reason.ShouldBe(timeout
            ? SubtitleProviderReason.ProviderTimeout
            : SubtitleProviderReason.ProviderUnavailable);
    }

    [Fact]
    public async Task SearchRateLimit_MapsToQuotaWithoutDownloadQuotaSemantics()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromException<SubtitleSearchResult>(
                new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12))),
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha, beta));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var outcome = result.ProviderOutcomes.Single(row => row.ProviderId == "Alpha");
        outcome.State.ShouldBe(SubtitleProviderState.Quota);
        outcome.Reason.ShouldBe(SubtitleProviderReason.SearchRateLimited);
    }

    [Fact]
    public async Task DownloadQuotaExhaustion_IsNotSettledAsSearchQuota()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromException<SubtitleSearchResult>(
                new SubtitleDownloadQuotaExhaustedException()),
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha, beta));

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleDownloadQuotaExhaustedException>(act);
    }

    [Fact]
    public async Task MinimumRequestGap_SpacesCallsOnTheInjectedClock()
    {
        // arrange
        var timestamps = new List<DateTimeOffset>();
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash])
        {
            Search = (_, _) =>
            {
                lock (timestamps)
                {
                    timestamps.Add(TimeProvider.System.GetUtcNow());
                }

                return Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
            },
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(gap: TimeSpan.FromMilliseconds(120), alpha));

        // act
        await Task.WhenAll(
            handler.HandleAsync(SearchQuery(), CancellationToken.None),
            handler.HandleAsync(SearchQuery(), CancellationToken.None));

        // assert
        timestamps.Count.ShouldBe(2);
        var ordered = timestamps.Order().ToArray();
        (ordered[1] - ordered[0]).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(90));
    }

    [Fact]
    public async Task CallerCancellation_PropagatesInsteadOfBecomingProviderTimeout()
    {
        // arrange
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, token) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            },
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var lookup = CreateLookup(alpha, beta);
        var handler = CreateHandler(lookup);

        // act
        var pending = handler.HandleAsync(SearchQuery(), cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var act = async () => await pending;

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
        lookup.LastObservation("Alpha").ShouldBeNull();
    }

    [Fact]
    public async Task StableMerge_UsesConfiguredProviderOrderInsteadOfCompletionOrder()
    {
        // arrange
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, _) =>
            {
                await gate.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                return CandidateResult(1, "Alpha release");
            },
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) =>
            {
                gate.TrySetResult();
                return Task.FromResult(CandidateResult(2, "Beta release"));
            },
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha, beta));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ProviderId).ShouldBe(["Alpha", "Beta"]);
        result.ProviderOutcomes.Select(outcome => outcome.ProviderId).ShouldBe(["Alpha", "Beta"]);
    }

    private static SubtitleSearchResult CandidateResult(long fileId, string release) =>
        new([new SubtitleCandidate(fileId, "en", 5, false, release)], SubtitleQuota.Unknown);

    private void Arrange(bool withIdentifiers)
    {
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            new MovieId(MovieIdValue),
            "Heat",
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            withIdentifiers
                ? new MovieMetadata("Heat", imdbId: new ImdbId("tt0133093"), tmdbId: 119)
                : null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(
            new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(_ =>
            new MemoryStream(new byte[MovieHash.MinimumEligibleLength * 2]));
    }

    private static SearchSubtitlesQuery SearchQuery() =>
        new(new MovieId(MovieIdValue), "en");

    private static SubtitleProviderLookup CreateLookup(
        params StubProvider[] providers) =>
        CreateLookup(TimeSpan.Zero, providers);

    private static SubtitleProviderLookup CreateLookup(
        TimeSpan gap,
        params StubProvider[] providers) =>
        new(
            providers,
            [.. providers.Select(provider => SubtitleProviderConfiguration.Usable(
                provider.ProviderId,
                provider.DeclaredCapabilities,
                gap,
                TimeSpan.FromSeconds(5)))],
            [.. providers.Select(provider => provider.ProviderId)],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

    private SearchSubtitlesQueryHandler CreateHandler(SubtitleProviderLookup lookup) =>
        new(
            catalog,
            scanner,
            reader,
            fallbackProvider,
            new SubtitleCandidateBinder(
                TimeProvider.System,
                new Random(20260304),
                () => TimeSpan.FromMinutes(5),
                () => 1000),
            OptionsFactory.Create(new SubtitlesOptions
            {
                SaveEnabled = true,
                PreferredLanguages = ["en"],
            }),
            OptionsFactory.Create(ConfiguredProviderOptions()),
            new SubtitleLinkHostRefusals(),
            lookup);

    private static SubtitleProviderOptions ConfiguredProviderOptions() =>
        new()
        {
            ApiKey = "sentinel-key",
            UserAgent = "LamuFlix/test",
            BaseUrl = "https://api.opensubtitles.invalid",
            DownloadAllowedHosts = ["dl.opensubtitles.invalid"],
            DownloadLinkHost = "dl.opensubtitles.invalid",
            MaxDownloadBytes = 4096,
            RequestTimeout = TimeSpan.FromSeconds(5),
        };

    private sealed class StubProvider(string providerId, IReadOnlyList<SubtitleSearchInputKind> capabilities)
        : ISubtitleProvider
    {
        public string ProviderId { get; } = providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities { get; } = capabilities;

        public Func<SubtitleSearch, CancellationToken, Task<SubtitleSearchResult>> Search { get; init; } =
            (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public List<SubtitleSearch> Searches { get; } = [];

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
        {
            lock (Searches)
            {
                Searches.Add(search);
            }

            return Search(search, cancellationToken);
        }

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }
}
