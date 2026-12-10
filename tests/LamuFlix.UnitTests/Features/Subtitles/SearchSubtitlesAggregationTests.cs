using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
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
    public async Task HashAndTitleCapabilities_WithExternalIdsAvailable_SkipsUnsupportedInputs()
    {
        // arrange
        var alpha = new StubProvider("Alpha",
            [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[1].Title.ShouldBe("Heat");
        alpha.Searches.ShouldAllBe(search => search.ImdbId == null && search.TmdbId == null);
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
        alpha.Searches[0].ImdbId.ShouldBeNull();
        alpha.Searches[1].MovieHash.ShouldBeNull();
        alpha.Searches[1].ImdbId.ShouldBe("tt0133093");
        alpha.Searches[2].MovieHash.ShouldBeNull();
        alpha.Searches[2].TmdbId.ShouldBe(119);
        result.ProviderOutcomes.Single().Reason.ShouldBe(SubtitleProviderReason.Ok);
        result.Candidates.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAndTimeout_ContinuePastNonBlockingFailuresAndReportOneOutcome(bool timeout)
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
        alpha.Searches.Count.ShouldBe(4);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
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
        var clock = new FakeTimeProvider();
        var timestamps = new List<DateTimeOffset>();
        var firstSearch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash])
        {
            Search = (_, _) =>
            {
                lock (timestamps)
                {
                    timestamps.Add(clock.GetUtcNow());
                }

                firstSearch.TrySetResult();
                return Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
            },
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(clock, TimeSpan.FromMilliseconds(120), alpha), timeProvider: clock);

        // act
        var first = handler.HandleAsync(SearchQuery(), CancellationToken.None);
        var second = handler.HandleAsync(SearchQuery(), CancellationToken.None);
        await firstSearch.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var combined = Task.WhenAll(first, second);
        for (var step = 0; step < 100 && !combined.IsCompleted; step++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(30));
            await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
        }

        await combined.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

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

    [Fact]
    public async Task AllProvidersUnusable_ThrowsWithOrderedOutcomes()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All);
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [new SubtitleProviderConfiguration("Alpha", Enabled: false, Configured: true, UnsafeBaseUrl: false, SubtitleSearchCapabilities.All, TimeSpan.Zero)],
            ["Alpha"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(lookup);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var failure = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        failure.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
        alpha.Searches.ShouldBeEmpty();
        SubtitleProviderOutcomeCarrier.TryRead(failure, out var outcomes).ShouldBeTrue();
        outcomes.ShouldHaveSingleItem();
        outcomes[0].ProviderId.ShouldBe("Alpha");
        outcomes[0].State.ShouldBe(SubtitleProviderState.Off);
    }

    [Fact]
    public async Task MixedUsableAndOff_SucceedsWithFirstUsableQuotaAndDownloadEnabled()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All);
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All);
        var lookup = new SubtitleProviderLookup(
            [alpha, beta],
            [
                SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero),
                new SubtitleProviderConfiguration("Beta", Enabled: false, Configured: true, UnsafeBaseUrl: false, SubtitleSearchCapabilities.All, TimeSpan.Zero),
            ],
            ["Alpha", "Beta"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(lookup);

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.DownloadEnabled.ShouldBeTrue();
        result.ProviderOutcomes.Select(outcome => outcome.ProviderId).ShouldBe(["Alpha", "Beta"]);
        result.ProviderOutcomes.Single(outcome => outcome.ProviderId == "Beta").State.ShouldBe(SubtitleProviderState.Off);
        beta.Searches.ShouldBeEmpty();
        lookup.LastObservation("Beta").ShouldNotBeNull().Outcome.State.ShouldBe(SubtitleProviderState.Off);
    }

    [Fact]
    public async Task LegacyOptionsValidationFailure_AttachesOfflineOutcomes()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var failing = Substitute.For<IOptions<SubtitleProviderOptions>>();
        failing.Value.Returns(_ => throw new OptionsValidationException(
            SubtitleProviderOptions.SectionName,
            typeof(SubtitleProviderOptions),
            ["The ApiKey field must be provided."]));
        var handler = new SearchSubtitlesQueryHandler(
            catalog,
            scanner,
            reader,
            fallbackProvider,
            new SubtitleCandidateBinder(TimeProvider.System, new Random(20260304), () => TimeSpan.FromMinutes(5), () => 1000),
            OptionsFactory.Create(new SubtitlesOptions { SaveEnabled = true, PreferredLanguages = ["en"] }),
            failing,
            new SubtitleLinkHostRefusals());

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var failure = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        failure.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
        SubtitleProviderOutcomeCarrier.TryRead(failure, out var outcomes).ShouldBeTrue();
        var outcome = outcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Off);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderNotConfigured);
    }

    [Fact]
    public async Task LegacyMissingApiKey_SettlesProviderNotConfiguredWithoutUpstreamIo()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Legacy", SubtitleSearchCapabilities.All);
        var handler = CreateHandler(providerOptions: ConfiguredProviderOptions() with { ApiKey = "" }, legacyProvider: legacy);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var failure = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        SubtitleProviderOutcomeCarrier.TryRead(failure, out var outcomes).ShouldBeTrue();
        var outcome = outcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Off);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderNotConfigured);
        legacy.Searches.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task LegacyBlankApiKey_SettlesProviderNotConfiguredWithoutUpstreamIo(string apiKey)
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Legacy", SubtitleSearchCapabilities.All);
        var handler = CreateHandler(providerOptions: ConfiguredProviderOptions() with { ApiKey = apiKey }, legacyProvider: legacy);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        legacy.Searches.ShouldBeEmpty();
    }

    [Fact]
    public async Task LegacyMissingHosts_SettlesProviderNotConfiguredWithoutUpstreamIo()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Legacy", SubtitleSearchCapabilities.All);
        var handler = CreateHandler(providerOptions: ConfiguredProviderOptions() with { DownloadAllowedHosts = [] }, legacyProvider: legacy);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        legacy.Searches.ShouldBeEmpty();
    }

    [Fact]
    public async Task LegacyZeroMaxDownloadBytes_SettlesProviderNotConfiguredWithoutUpstreamIo()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Legacy", SubtitleSearchCapabilities.All);
        var handler = CreateHandler(providerOptions: ConfiguredProviderOptions() with { MaxDownloadBytes = 0 }, legacyProvider: legacy);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        legacy.Searches.ShouldBeEmpty();
    }

    [Fact]
    public async Task LegacyZeroRequestTimeout_SettlesProviderNotConfiguredWithoutUpstreamIo()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Legacy", SubtitleSearchCapabilities.All);
        var handler = CreateHandler(providerOptions: ConfiguredProviderOptions() with { RequestTimeout = TimeSpan.Zero }, legacyProvider: legacy);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        legacy.Searches.ShouldBeEmpty();
    }

    [Fact]
    public async Task EmptyDeclaredCapabilities_YieldNoSearchInput()
    {
        // arrange
        var alpha = new StubProvider("Alpha", []);
        Arrange(withIdentifiers: true);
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
    public async Task BlankLegacyProviderId_FallsBackToOpenSubtitles()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(CandidateResult(1, "Heat.1995.1080p-GROUP")),
        };
        var handler = CreateHandler(legacyProvider: legacy);

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.ProviderOutcomes.Single().ProviderId.ShouldBe("OpenSubtitles");
    }

    [Fact]
    public async Task CustomLegacyProviderId_IsPreserved()
    {
        // arrange
        Arrange(withIdentifiers: false);
        var legacy = new StubProvider("Custom", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(CandidateResult(1, "Heat.1995.1080p-GROUP")),
        };
        var handler = CreateHandler(legacyProvider: legacy);

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.ProviderOutcomes.Single().ProviderId.ShouldBe("Custom");
    }

    [Fact]
    public async Task RequestTimeout_FiresBeforeASlowProvider()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), token);
                return CandidateResult(1, "Heat.1995.1080p-GROUP");
            },
        };
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero, TimeSpan.FromMilliseconds(50))],
            ["Alpha"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(lookup);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderTimeoutException>(act);
    }

    [Fact]
    public async Task ZeroRequestTimeout_DisablesTheTimeout()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), token);
                return CandidateResult(1, "Heat.1995.1080p-GROUP");
            },
        };
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero, TimeSpan.Zero)],
            ["Alpha"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(lookup);

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.ShouldNotBeEmpty();
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Ok);
    }

    [Fact]
    public async Task NegativeRequestTimeout_DisablesTheTimeout()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), token);
                return CandidateResult(1, "Heat.1995.1080p-GROUP");
            },
        };
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero, TimeSpan.FromMilliseconds(-2))],
            ["Alpha"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(lookup);

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.ShouldNotBeEmpty();
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Ok);
    }

    [Fact]
    public async Task FailingRegistration_ObservesTheFailureOutcome()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()),
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: true);
        var lookup = CreateLookup(alpha, beta);
        var handler = CreateHandler(lookup);

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var observation = lookup.LastObservation("Alpha").ShouldNotBeNull();
        observation.Outcome.State.ShouldBe(SubtitleProviderState.Timeout);
        observation.Outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderTimeout);
        lookup.LastObservation("Beta").ShouldNotBeNull().Outcome.State.ShouldBe(SubtitleProviderState.Ok);
    }

    [Fact]
    public async Task LegacyProviderFailure_AttachesOutcomesAndObservesWhenLookedUp()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
        };
        Arrange(withIdentifiers: false);
        var lookup = CreateLookup(alpha);
        var handler = CreateHandler(lookup);

        // act
        var act = () => handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var failure = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        SubtitleProviderOutcomeCarrier.TryRead(failure, out var outcomes).ShouldBeTrue();
        var outcome = outcomes.ShouldHaveSingleItem();
        outcome.ProviderId.ShouldBe("Alpha");
        outcome.State.ShouldBe(SubtitleProviderState.Failed);
        lookup.LastObservation("Alpha").ShouldNotBeNull().Outcome.ShouldBe(outcome);
    }

    [Fact]
    public async Task BlankCandidateProviderIds_FallBackToTheRegistrationId()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(1, "en", 5, false, "Heat.1995.1080p-GROUP") { ProviderId = " " },
                    // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the fallback
                    new SubtitleCandidate(2, "en", 5, false, "Heat.1995.1080p-GROUP") { ProviderId = null! },
                ],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ProviderId).ShouldBe(["Alpha", "Alpha"]);
    }

    [Fact]
    public async Task ProviderIndex_OrdersBeforeReleaseName()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(CandidateResult(1, "Heat.1995.720p-ZZZ")),
        };
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All)
        {
            Search = (_, _) => Task.FromResult(CandidateResult(2, "Heat.1995.720p-AAA")),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha, beta));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ProviderId).ShouldBe(["Alpha", "Beta"]);
    }

    [Fact]
    public async Task ExactStage_IssuesOneDedicatedHashRequestPerLanguage()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count(search => !string.IsNullOrWhiteSpace(search.MovieHash)).ShouldBe(1);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[0].Title.ShouldBeNull();
        alpha.Searches[0].ImdbId.ShouldBeNull();
        alpha.Searches[0].TmdbId.ShouldBeNull();
        alpha.Searches.ShouldAllBe(search => search.Title != "Heat.1995.1080p");
    }

    [Fact]
    public async Task NoHashCapability_IssuesNoHashRequest()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ]);
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.ShouldNotBeEmpty();
        alpha.Searches.ShouldAllBe(search => string.IsNullOrWhiteSpace(search.MovieHash));
    }

    [Fact]
    public async Task NoUsableHash_IssuesNoHashRequest()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: true);
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(new MemoryStream([]));
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.ShouldNotBeEmpty();
        alpha.Searches.ShouldAllBe(search => string.IsNullOrWhiteSpace(search.MovieHash));
        alpha.Searches[0].ImdbId.ShouldBe("tt0133093");
    }

    [Fact]
    public async Task BroadStage_RunsAfterAnExactHit()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash)
                    ? [new SubtitleCandidate(2, "en", 1, false, "Heat.1995.Title-GROUP")]
                    : [new SubtitleCandidate(1, "en", 1, true, "Heat.1995.Hash-GROUP") { ExplicitHashMatch = true }],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[1].MovieHash.ShouldBeNull();
        alpha.Searches[1].Title.ShouldBe("Heat");
        result.Candidates.Select(candidate => candidate.ReleaseName)
            .ShouldBe(["Heat.1995.Hash-GROUP", "Heat.1995.Title-GROUP"]);
    }

    [Fact]
    public async Task BroadStage_RunsWhenTheExactStageIsSkipped()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (_, _) => Task.FromResult(CandidateResult(1, "Heat.1995.1080p-GROUP")),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var search = alpha.Searches.ShouldHaveSingleItem();
        search.MovieHash.ShouldBeNull();
        search.Title.ShouldBe("Heat");
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p-GROUP");
    }

    [Fact]
    public async Task BroadStage_TriesImdbThenTmdbAndStopsAtItsFirstLanguageValidResult()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                search.TmdbId is not null
                    ? [new SubtitleCandidate(9, "en", 1, false, "Heat.1995.TMDB-GROUP")]
                    : [],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[0].ImdbId.ShouldBe("tt0133093");
        alpha.Searches[1].TmdbId.ShouldBe(119);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.TMDB-GROUP");
    }

    [Fact]
    public async Task BroadStage_SkipsUnsupportedAndUnformableInputs()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.ImdbId, SubtitleSearchInputKind.TitleAndYear]);
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var search = alpha.Searches.ShouldHaveSingleItem();
        search.ImdbId.ShouldBeNull();
        search.Title.ShouldBe("Heat");
    }

    [Fact]
    public async Task BroadStage_WrongLanguageOnlyStepFallsThroughToTheNextValidStep()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                search.ImdbId is not null
                    ? [new SubtitleCandidate(1, "ko", 900, false, "Heat.1995.1080p.KO-GROUP")]
                    : [new SubtitleCandidate(2, "pt-BR", 5, false, "Heat.1995.1080p.BR-GROUP")],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[1].TmdbId.ShouldBe(119);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.BR-GROUP");
        result.Candidates.ShouldAllBe(candidate => candidate.Language == "pt-BR");
    }

    [Fact]
    public async Task SubDl_BroadOnly_DoesNotIncreaseItsRequestCount()
    {
        // arrange
        var alpha = new StubProvider("SubDL", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ]);
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(3);
        alpha.Searches.ShouldAllBe(search => string.IsNullOrWhiteSpace(search.MovieHash));
    }

    [Fact]
    public async Task ExactAndBroadStages_KeepTheMinimumRequestGapOnTheInjectedClock()
    {
        // arrange
        var clock = new FakeTimeProvider();
        var timestamps = new List<DateTimeOffset>();
        var firstSearch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (_, _) =>
            {
                lock (timestamps)
                {
                    timestamps.Add(clock.GetUtcNow());
                }

                firstSearch.TrySetResult();
                return Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
            },
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(clock, TimeSpan.FromMilliseconds(120), alpha), timeProvider: clock);

        // act
        var pending = handler.HandleAsync(SearchQuery(), CancellationToken.None);
        await firstSearch.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        for (var step = 0; step < 100 && !pending.IsCompleted; step++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(30));
            await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
        }

        await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        timestamps.Count.ShouldBe(2);
        var ordered = timestamps.Order().ToArray();
        (ordered[1] - ordered[0]).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(90));
    }

    [Fact]
    public async Task WholeProviderTimeout_StopsTheStageLoopOnTheInjectedClock()
    {
        // arrange
        var clock = new FakeTimeProvider();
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
        var beta = new StubProvider("Beta", SubtitleSearchCapabilities.All);
        Arrange(withIdentifiers: false);
        var lookup = new SubtitleProviderLookup(
            [alpha, beta],
            [
                SubtitleProviderConfiguration.Usable(
                    "Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero, TimeSpan.FromMilliseconds(50)),
                SubtitleProviderConfiguration.Usable(
                    "Beta", SubtitleSearchCapabilities.All, TimeSpan.Zero, TimeSpan.FromSeconds(5)),
            ],
            ["Alpha", "Beta"],
            clock,
            NullLogger<SubtitleProviderLookup>.Instance);
        var handler = CreateHandler(lookup, timeProvider: clock);

        // act
        var pending = handler.HandleAsync(SearchQuery(), CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        result.Candidates.ShouldBeEmpty();
        result.ProviderOutcomes.Single(outcome => outcome.ProviderId == "Alpha").State
            .ShouldBe(SubtitleProviderState.Timeout);
        alpha.Searches.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Merge_DuplicateAcrossStages_AppearsOnceAndKeepsItsExplicitTrueFlag()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash)
                    ? [
                        new SubtitleCandidate(501, "en", 5, false, "Heat.1995.1080p.BluRay-BROAD"),
                        new SubtitleCandidate(502, "en", 9, false, "Heat.1995.720p-BROAD") { ExplicitHashMatch = true },
                    ]
                    : [new SubtitleCandidate(501, "en", 5, true, "Heat.1995.1080p.BluRay-EXACT") { ExplicitHashMatch = true }],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Length.ShouldBe(2);
        result.Candidates.ShouldAllBe(candidate => candidate.HashMatch);
        result.Candidates[0].ReleaseName.ShouldBe("Heat.1995.1080p.BluRay-EXACT");
        result.Candidates.Select(candidate => candidate.ReleaseName)
            .ShouldNotContain("Heat.1995.1080p.BluRay-BROAD");
    }

    [Fact]
    public async Task Merge_ExplicitTrueFromTheBroadStage_IsRetainedOnTheFirstRow()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash)
                    ? [new SubtitleCandidate(501, "en", 5, false, "Heat.1995.1080p.BluRay-BROAD") { ExplicitHashMatch = true }]
                    : [new SubtitleCandidate(501, "en", 5, false, "Heat.1995.1080p.BluRay-EXACT")],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.ReleaseName.ShouldBe("Heat.1995.1080p.BluRay-EXACT");
        candidate.HashMatch.ShouldBeTrue();
    }

    [Fact]
    public async Task HashResponseRowWithoutAnExplicitFlag_KeepsItsScoreAndNeverGainsAMarker()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash])
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(504, "en", 5, true, "Heat.1995.720p.BluRay-x264")],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.HashMatch.ShouldBeFalse();
        candidate.MatchPercent.ShouldBe(SubtitleMatchScorer.MovieHashMatchPercent);
    }

    [Fact]
    public async Task Merge_ConflictingReleaseMetadata_FirstStageRowSuppliesDisplayAndScore()
    {
        // arrange
        const string exactRelease = "Heat.1995.1080p.BluRay-EXACT";
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash)
                    ? [
                        new SubtitleCandidate(501, "en", 5, false, "Unrelated.Release-BROAD") { ExplicitHashMatch = true },
                        new SubtitleCandidate(502, "en", 900, true, "Heat.1995.720p-BROAD"),
                    ]
                    : [new SubtitleCandidate(501, "en", 5, false, exactRelease)],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Length.ShouldBe(2);
        var candidate = result.Candidates[0];
        candidate.ReleaseName.ShouldBe(exactRelease);
        candidate.HashMatch.ShouldBeTrue();
        candidate.MatchPercent.ShouldBe(
            SubtitleMatchScorer.Score("Heat.1995.1080p", exactRelease, false));
        candidate.DownloadCount.ShouldBe(5);
        result.Candidates[1].HashMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task ExplicitHashMatches_ListFirstInsideTheLanguageGroup()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (_, _) => Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(601, "en", 900, false, "Heat.1995.1080p-GROUP"),
                    new SubtitleCandidate(602, "en", 1, false, "Unrelated.Release-GROUP") { ExplicitHashMatch = true },
                ],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ReleaseName)
            .ShouldBe(["Unrelated.Release-GROUP", "Heat.1995.1080p-GROUP"]);
        result.Candidates[0].HashMatch.ShouldBeTrue();
        result.Candidates[1].HashMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task PartialResults_LanguageValidRowsBeforeAFailure_SurviveTheSettlement()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => string.IsNullOrWhiteSpace(search.MovieHash)
                ? Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure"))
                : Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(1, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                    SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        candidate.HashMatch.ShouldBeTrue();
        var outcome = result.ProviderOutcomes.Single();
        outcome.State.ShouldBe(SubtitleProviderState.Failed);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderUnavailable);
    }

    [Fact]
    public async Task PartialResults_NonBlockingExactStageFailure_StillRunsTheBroadStage()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => string.IsNullOrWhiteSpace(search.MovieHash)
                ? Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(2, "en", 1, false, "Heat.1995.Title-GROUP")], SubtitleQuota.Unknown))
                : Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[1].Title.ShouldBe("Heat");
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.Title-GROUP");
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Failed);
    }

    [Fact]
    public async Task PartialResults_NonBlockingBroadStepFailure_TriesTheNextPermittedStep()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ])
        {
            Search = (search, _) => search.ImdbId is not null
                ? Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure"))
                : Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(9, "en", 1, false, "Heat.1995.TMDB-GROUP")], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[1].TmdbId.ShouldBe(119);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.TMDB-GROUP");
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Failed);
    }

    [Fact]
    public async Task PartialResults_QuotaFailure_StopsFurtherCallsAndKeepsAccumulatedRows()
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (search, _) => search.ImdbId is not null
                ? Task.FromException<SubtitleSearchResult>(
                    new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12)))
                : Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(1, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                    SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[1].ImdbId.ShouldBe("tt0133093");
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        var outcome = result.ProviderOutcomes.Single();
        outcome.State.ShouldBe(SubtitleProviderState.Quota);
        outcome.Reason.ShouldBe(SubtitleProviderReason.SearchRateLimited);
    }

    [Fact]
    public async Task PartialResults_ExpiredSharedDeadline_StopsFurtherCallsAndKeepsAccumulatedRows()
    {
        // arrange
        var clock = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = async (_, token) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    return new SubtitleSearchResult(
                        [new SubtitleCandidate(1, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                        SubtitleQuota.Unknown);
                }

                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            },
        };
        Arrange(withIdentifiers: true);
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable(
                "Alpha",
                SubtitleSearchCapabilities.All,
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(50))],
            ["Alpha"],
            clock,
            NullLogger<SubtitleProviderLookup>.Instance);
        var handler = CreateHandler(lookup, timeProvider: clock);

        // act
        var pending = handler.HandleAsync(SearchQuery(), CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        var outcome = result.ProviderOutcomes.Single();
        outcome.State.ShouldBe(SubtitleProviderState.Timeout);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderTimeout);
    }

    [Theory]
    [InlineData("generic", "timeout", SubtitleProviderState.Timeout, SubtitleProviderReason.ProviderTimeout)]
    [InlineData("timeout", "generic", SubtitleProviderState.Timeout, SubtitleProviderReason.ProviderTimeout)]
    [InlineData("timeout", "quota", SubtitleProviderState.Quota, SubtitleProviderReason.SearchRateLimited)]
    [InlineData("quota", "generic", SubtitleProviderState.Quota, SubtitleProviderReason.SearchRateLimited)]
    public async Task PartialResults_MoreThanOneFailure_ReportsOneOutcomeByPrecedence(
        string firstFailure,
        string secondFailure,
        SubtitleProviderState expectedState,
        SubtitleProviderReason expectedReason)
    {
        // arrange
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (search, _) =>
            {
                if (!string.IsNullOrWhiteSpace(search.MovieHash))
                {
                    return Task.FromResult(new SubtitleSearchResult(
                        [new SubtitleCandidate(1, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                        SubtitleQuota.Unknown));
                }

                if (search.ImdbId is not null)
                {
                    return Failure(firstFailure);
                }

                return search.TmdbId is not null ? Failure(secondFailure)
                    : Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
            },
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(expectedState);
        outcome.Reason.ShouldBe(expectedReason);
    }

    [Fact]
    public async Task PartialResults_NoBroadRowAndNoFailure_KeepsTheExactRows()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                string.IsNullOrWhiteSpace(search.MovieHash)
                    ? []
                    : [new SubtitleCandidate(1, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.Ok);
    }

    [Fact]
    public async Task PartialResults_TwoLanguageSearchesSharingARegistration_KeepTheGapAndStopAtTheDeadline()
    {
        // arrange
        var clock = new FakeTimeProvider();
        var timestamps = new List<DateTimeOffset>();
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) =>
            {
                lock (timestamps)
                {
                    timestamps.Add(clock.GetUtcNow());
                }

                return Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(1, search.PreferredLanguages[0], 4, false, "Heat.1995.Title-GROUP")],
                    SubtitleQuota.Unknown));
            },
        };
        Arrange(withIdentifiers: false);
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable(
                "Alpha",
                [SubtitleSearchInputKind.TitleAndYear],
                TimeSpan.FromMilliseconds(120),
                TimeSpan.FromMilliseconds(50))],
            ["Alpha"],
            clock,
            NullLogger<SubtitleProviderLookup>.Instance);
        var handler = CreateHandler(lookup, timeProvider: clock);

        // act
        var first = handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = new SubtitleSearchProgress() },
            CancellationToken.None);
        var second = handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR") { Progress = new SubtitleSearchProgress() },
            CancellationToken.None);
        var combined = Task.WhenAll(first, second);
        for (var step = 0; step < 100 && !combined.IsCompleted; step++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(30));
            await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
        }

        var results = await combined.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        timestamps.ShouldHaveSingleItem();
        results[0].Candidates.ShouldHaveSingleItem().Language.ShouldBe("en");
        results[1].Candidates.ShouldBeEmpty();
        var outcome = results[1].ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Timeout);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderTimeout);
    }

    [Fact]
    public async Task GroupF_NonBlockingFailureOnTheExactStage_StillRunsTheBroadStage()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => string.IsNullOrWhiteSpace(search.MovieHash)
                ? Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(2, "en", 1, false, "Heat.1995.Title-GROUP")], SubtitleQuota.Unknown))
                : Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        alpha.Searches[1].Title.ShouldBe("Heat");
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.Title-GROUP");
    }

    [Fact]
    public async Task GroupF_NonBlockingFailureOnAnEarlierBroadStep_StillRunsTheNextPermittedStep()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [
            SubtitleSearchInputKind.ImdbId,
            SubtitleSearchInputKind.TmdbId,
            SubtitleSearchInputKind.TitleAndYear,
        ])
        {
            Search = (search, _) => search.ImdbId is not null
                ? Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure"))
                : Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(9, "en", 1, false, "Heat.1995.TMDB-GROUP")], SubtitleQuota.Unknown)),
        };
        Arrange(withIdentifiers: true);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(SearchQuery(), CancellationToken.None);

        // assert
        alpha.Searches.Count.ShouldBe(2);
        alpha.Searches[1].TmdbId.ShouldBe(119);
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.TMDB-GROUP");
    }

    [Fact]
    public async Task GroupF_QuotaFailure_StopsFurtherCalls()
    {
        // arrange
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = (search, _) => string.IsNullOrWhiteSpace(search.MovieHash)
                ? Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown))
                : Task.FromException<SubtitleSearchResult>(
                    new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12))),
        };
        Arrange(withIdentifiers: false);
        var handler = CreateHandler(CreateLookup(alpha));

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = new SubtitleSearchProgress() },
            CancellationToken.None);

        // assert
        alpha.Searches.ShouldHaveSingleItem();
        result.Candidates.ShouldBeEmpty();
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Quota);
    }

    [Fact]
    public async Task GroupF_ExpiredSharedDeadline_StopsFurtherCalls()
    {
        // arrange
        var clock = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var alpha = new StubProvider("Alpha", [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear])
        {
            Search = async (_, token) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            },
        };
        Arrange(withIdentifiers: false);
        var lookup = new SubtitleProviderLookup(
            [alpha],
            [SubtitleProviderConfiguration.Usable(
                "Alpha",
                [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear],
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(50))],
            ["Alpha"],
            clock,
            NullLogger<SubtitleProviderLookup>.Instance);
        var handler = CreateHandler(lookup, timeProvider: clock);

        // act
        var pending = handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = new SubtitleSearchProgress() },
            CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        alpha.Searches.ShouldHaveSingleItem();
        result.Candidates.ShouldBeEmpty();
        result.ProviderOutcomes.Single().State.ShouldBe(SubtitleProviderState.Timeout);
    }

    private static Task<SubtitleSearchResult> Failure(string kind) => kind switch
    {
        "timeout" => Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()),
        "quota" => Task.FromException<SubtitleSearchResult>(
            new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12))),
        _ => Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")),
    };

    private static SubtitleSearchResult CandidateResult(long fileId, string release) =>
        new([new SubtitleCandidate(fileId, "en", 5, false, release)], SubtitleQuota.Unknown);

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool HandleAsync_GeneratedStageRows_EachFileIdAppearsExactlyOnce(int seed)
    {
        var random = new Random(seed);
        var exact = GeneratedRows(random, random.Next(6));
        var broad = GeneratedRows(random, random.Next(6));

        var result = RunGeneratedCase(exact, broad);

        var expected = exact.Concat(broad).Select(row => row.ReleaseName).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var actual = result.Candidates.Select(candidate => candidate.ReleaseName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        return expected.SequenceEqual(actual);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool HandleAsync_GeneratedStageRows_ExplicitTrueMarkerIsPreservedAndNeverInvented(int seed)
    {
        var random = new Random(seed);
        var exact = GeneratedRows(random, random.Next(6));
        var broad = GeneratedRows(random, random.Next(6));

        var result = RunGeneratedCase(exact, broad);

        var marked = exact.Concat(broad)
            .Where(row => row.ExplicitHashMatch == true)
            .Select(row => row.ReleaseName)
            .ToHashSet(StringComparer.Ordinal);
        return result.Candidates.All(candidate => candidate.HashMatch == marked.Contains(candidate.ReleaseName));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool HandleAsync_GeneratedStageRows_ExplicitPartitionIsFirstAndOrderIsStable(int seed)
    {
        var random = new Random(seed);
        var exact = GeneratedRows(random, random.Next(6));
        var broad = GeneratedRows(random, random.Next(6));

        var first = RunGeneratedCase(exact, broad);
        var second = RunGeneratedCase(exact, broad);

        return SameOrder(first, second) && PartitionsAreOrdered(first.Candidates);
    }

    private static bool SameOrder(SearchSubtitlesResult first, SearchSubtitlesResult second) =>
        first.Candidates.Select(candidate => (candidate.ReleaseName, candidate.HashMatch, candidate.MatchPercent, candidate.DownloadCount))
            .SequenceEqual(second.Candidates.Select(candidate => (candidate.ReleaseName, candidate.HashMatch, candidate.MatchPercent, candidate.DownloadCount)));

    private static bool PartitionsAreOrdered(IReadOnlyList<SubtitleSearchCandidate> candidates)
    {
        for (var index = 0; index + 1 < candidates.Count; index++)
        {
            if (!RespectsOrder(candidates[index], candidates[index + 1]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool RespectsOrder(SubtitleSearchCandidate first, SubtitleSearchCandidate second)
    {
        if (first.HashMatch != second.HashMatch)
        {
            return first.HashMatch;
        }

        if (first.MatchPercent != second.MatchPercent)
        {
            return first.MatchPercent > second.MatchPercent;
        }

        if (first.DownloadCount != second.DownloadCount)
        {
            return first.DownloadCount > second.DownloadCount;
        }

        return string.CompareOrdinal(first.ReleaseName, second.ReleaseName) <= 0;
    }

    private SearchSubtitlesResult RunGeneratedCase(SubtitleCandidate[] exact, SubtitleCandidate[] broad)
    {
        Arrange(withIdentifiers: false);
        var alpha = new StubProvider("Alpha", SubtitleSearchCapabilities.All)
        {
            Search = (search, _) => Task.FromResult(new SubtitleSearchResult(
                search.MovieHash is not null ? exact : broad, SubtitleQuota.Unknown)),
        };
        var handler = CreateHandler(CreateLookup(alpha));
        return handler.HandleAsync(SearchQuery(), CancellationToken.None).GetAwaiter().GetResult();
    }

    private static SubtitleCandidate[] GeneratedRows(Random random, int count)
    {
        var rows = new SubtitleCandidate[count];
        for (var index = 0; index < count; index++)
        {
            var fileId = random.Next(4);
            rows[index] = new SubtitleCandidate(
                fileId,
                "en",
                random.Next(4),
                random.Next(2) == 0,
                $"File{fileId}")
            {
                ExplicitHashMatch = random.Next(3) switch { 0 => null, 1 => false, _ => true },
            };
        }

        return rows;
    }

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

    private static SearchSubtitlesQuery SearchQuery(string language = "en") =>
        new(new MovieId(MovieIdValue), language);

    private static SubtitleProviderLookup CreateLookup(
        params StubProvider[] providers) =>
        CreateLookup(TimeSpan.Zero, providers);

    private static SubtitleProviderLookup CreateLookup(
        TimeSpan gap,
        params StubProvider[] providers) =>
        CreateLookup(TimeProvider.System, gap, providers);

    private static SubtitleProviderLookup CreateLookup(
        TimeProvider clock,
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
            clock,
            NullLogger<SubtitleProviderLookup>.Instance);

    private SearchSubtitlesQueryHandler CreateHandler(
        SubtitleProviderLookup? lookup = null,
        SubtitleProviderOptions? providerOptions = null,
        ISubtitleProvider? legacyProvider = null,
        TimeProvider? timeProvider = null) =>
        new(
            catalog,
            scanner,
            reader,
            legacyProvider ?? fallbackProvider,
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
            OptionsFactory.Create(providerOptions ?? ConfiguredProviderOptions()),
            new SubtitleLinkHostRefusals(),
            lookup,
            timeProvider);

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
