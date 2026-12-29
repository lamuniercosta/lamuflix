using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Microsoft.Extensions.Logging.Abstractions;
using OptionsFactory = Microsoft.Extensions.Options.Options;
using ProviderOptionsAccessor = Microsoft.Extensions.Options.IOptions<LamuFlix.Core.Options.SubtitleProviderOptions>;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SearchSubtitlesQueryHandlerTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly ILibraryFileReader reader = Substitute.For<ILibraryFileReader>();
    private readonly ISubtitleProvider provider = Substitute.For<ISubtitleProvider>();

    [Fact]
    public async Task HandleAsync_NullQuery_ThrowsArgumentNullException()
    {
        // arrange
        var handler = CreateHandler();

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => handler.HandleAsync(null!, CancellationToken.None);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("xx-YY")]
    public async Task HandleAsync_UnsupportedLanguage_RejectsTheRequestBeforeAnyProviderCall(string? language)
    {
        // arrange
        Arrange();
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), language), CancellationToken.None);

        // assert
        var exception = await Should.ThrowAsync<SubtitleRequestRejectedException>(act);
        exception.Message.ShouldBe("The requested subtitle language is not a supported language code.");
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(" pt-br ")]
    [InlineData("PT-BR")]
    [InlineData("pob")]
    public async Task HandleAsync_LanguageSpacingCaseAndAliasDifferences_EmitTheCanonicalCatalogCode(string requested)
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), requested), CancellationToken.None);

        // assert
        searches.ShouldNotBeEmpty();
        searches.ShouldAllBe(search => search.PreferredLanguages.Count == 1
            && search.PreferredLanguages[0] == "pt-BR");
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_EmptyPreferredLanguages_ExplicitSupportedLanguageStillSearches()
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler(preferredLanguages: []);

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
        searches.ShouldNotBeEmpty();
        foreach (var search in searches)
        {
            search.PreferredLanguages.ShouldBe(["en"]);
        }
    }

    [Fact]
    public async Task HandleAsync_MissingMovie_ThrowsMovieNotFound()
    {
        // arrange
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        var exception = await Should.ThrowAsync<SubtitleMovieNotFoundException>(act);
        exception.Message.ShouldBe("The movie is not present in the library.");
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_InvalidProviderConfiguration_ThrowsProviderNotConfigured()
    {
        // arrange
        Arrange();
        var handler = CreateHandler(providerConfigured: false);

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        var exception = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        exception.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_RecordedLinkHostRefusal_ThrowsProviderNotConfiguredNamingTheHost()
    {
        // arrange
        Arrange();
        var refusals = new SubtitleLinkHostRefusals();
        refusals.TryRecord("bad.example");
        var handler = CreateHandler(refusals: refusals);

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        var exception = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        exception.Message.ShouldContain("bad.example");
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ProviderRateLimit_ReportsASearchRateLimitRatherThanADownloadQuota()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleQuotaExceededException(TimeSpan.FromSeconds(30)));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleSearchRateLimitedException>(act);
    }

    [Fact]
    public async Task HandleAsync_ProviderTimeout_PropagatesTheTypedTimeout()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderTimeoutException());
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderTimeoutException>(act);
    }

    [Fact]
    public async Task HandleAsync_ProviderFailure_PropagatesTheTypedProviderFailure()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderFailureException("unusable search response"));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    [Fact]
    public async Task HandleAsync_Candidates_AreRankedByMatchThenDownloadsThenReleaseThenCandidateId()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(303, "en", 5, false, "Unrelated.Release-GROUP"),
                    new SubtitleCandidate(101, "en", 5, false, "Heat.1995.1080p.BluRay-GROUP"),
                    new SubtitleCandidate(202, "en", 99, true, "Heat.1995.720p-GROUP"),
                    new SubtitleCandidate(404, "en", 5, false, "Heat.1995.1080p.WEB-GROUP"),
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ReleaseName).ShouldBe(
        [
            "Heat.1995.720p-GROUP",
            "Heat.1995.1080p.BluRay-GROUP",
            "Heat.1995.1080p.WEB-GROUP",
            "Unrelated.Release-GROUP",
        ]);
        result.Candidates[0].MatchPercent.ShouldBe(SubtitleMatchScorer.MovieHashMatchPercent);
        result.Candidates.Select(candidate => candidate.MatchPercent)
            .ShouldBe(result.Candidates.Select(candidate => candidate.MatchPercent)
                .OrderByDescending(percent => percent));
        result.Candidates.Select(candidate => candidate.DownloadCount).ShouldBe([99, 5, 5, 5]);
    }

    [Fact]
    public async Task HandleAsync_EachCandidate_ReceivesADistinctOpaqueBindingAndKeepsItsQuota()
    {
        // arrange
        Arrange();
        var resetAt = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "en", 7, false, "Heat.1995.1080p-GROUP"),
                    new SubtitleCandidate(202, "en", 7, false, "Heat.1995.1080p-GROUP"),
                ],
                new SubtitleQuota(11, resetAt))));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Length.ShouldBe(2);
        result.Candidates.Select(candidate => candidate.CandidateId).Distinct().Count().ShouldBe(2);
        result.Candidates.ShouldAllBe(candidate =>
            candidate.CandidateId.Length == 32 && candidate.Language == "en" && candidate.DownloadCount == 7);
        result.Quota.RemainingDownloads.ShouldBe(11);
        result.Quota.ResetAtUtc.ShouldBe(resetAt);
    }

    [Fact]
    public async Task HandleAsync_UnknownQuota_KeepsNullFieldsRatherThanGuessing()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        result.Quota.RemainingDownloads.ShouldBeNull();
        result.Quota.ResetAtUtc.ShouldBeNull();
    }

    [Fact]
    public async Task HandleAsync_WritableLibrary_ReportsDownloadAvailabilityEnabled()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        var handler = CreateHandler(saveEnabled: true);

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.DownloadEnabled.ShouldBeTrue();
        result.DownloadReason.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_ReadOnlyLibrary_StillSearchesAndReportsTheReadOnlyReason()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 1, false, "Heat.1995.1080p-GROUP")],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler(saveEnabled: false);

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.DownloadEnabled.ShouldBeFalse();
        result.DownloadReason.ShouldBe(SubtitleProblemReasons.ReadOnlyLibrary);
        result.Candidates.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task HandleAsync_HashSearchWithoutCandidates_FallsBackToTheTitleSearch()
    {
        // arrange
        Arrange();
        var searches = new List<SubtitleSearch>();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var search = callInfo.Arg<SubtitleSearch>();
                searches.Add(search);
                return Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));
            });
        var handler = CreateHandler();

        // act
        await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        searches[1].MovieHash.ShouldBeNull();
        searches[1].Title.ShouldBe("Heat");
    }

    [Fact]
    public async Task HandleAsync_HashSearchWithCandidates_RunsTheBroadStageAfterTheExactHit()
    {
        // arrange
        Arrange();
        var hashCandidate = new SubtitleCandidate(101, "en", 7, true, "Heat.1995.1080p.BluRay-GROUP");
        var searches = RecordSearches(new SubtitleSearchResult([hashCandidate], SubtitleQuota.Unknown));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        searches[1].MovieHash.ShouldBeNull();
        searches[1].Title.ShouldBe("Heat");
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.CandidateId.ShouldNotBeNullOrWhiteSpace();
        candidate.Language.ShouldBe("en");
        candidate.ReleaseName.ShouldBe("Heat.1995.1080p.BluRay-GROUP");
        candidate.MatchPercent.ShouldBe(SubtitleMatchScorer.MovieHashMatchPercent);
        candidate.DownloadCount.ShouldBe(7);
    }

    [Fact]
    public async Task HandleAsync_HashSearchEmptyAndMissingTitle_ReturnsEmptyWithoutTitleSearch()
    {
        // arrange
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            new MovieId(MovieIdValue),
            string.Empty,
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(
            new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(new MemoryStream([]));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_NullReleaseName_EmitsEmptyReleaseName()
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult(
            [new SubtitleCandidate(101, "en", 7, true)],
            SubtitleQuota.Unknown));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        searches.ShouldNotBeEmpty();
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task HandleAsync_RequestCanceled_CancelsProviderSearchAndStopsTitleFallback()
    {
        // arrange
        Arrange();
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var searchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var searches = 0;
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                // ReSharper disable once AccessToModifiedClosure // call count is intentionally shared with the stub
                Interlocked.Increment(ref searches);
                searchStarted.TrySetResult();
                await using var registration = call.Arg<CancellationToken>().Register(
                    static state =>
                    {
                        if (state is TaskCompletionSource source)
                        {
                            source.TrySetResult();
                        }
                    },
                    canceled);
                await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            });
        using var requestAbort = new CancellationTokenSource();
        var handler = CreateHandler();

        // act
        var search = handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            requestAbort.Token);
        await searchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await requestAbort.CancelAsync();

        // assert
        await Should.ThrowAsync<OperationCanceledException>(search);
        canceled.Task.IsCompleted.ShouldBeTrue();
        Volatile.Read(ref searches).ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_EqualMatchPercents_OrdersByDownloadCount()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "en", 1, false, "Heat.1995.1080p.A-GROUP"),
                    new SubtitleCandidate(202, "en", 99, false, "Heat.1995.1080p.B-GROUP"),
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.DownloadCount).ShouldBe([99, 1]);
    }

    [Fact]
    public async Task HandleAsync_DifferingMatchPercents_OrdersByMatchBeforeDownloads()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "en", 99, false, "Heat.1995.1080p.B-GROUP"),
                    new SubtitleCandidate(202, "en", 1, true, "Heat.1995.720p-GROUP"),
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.MatchPercent).ShouldBe(
        [
            SubtitleMatchScorer.MovieHashMatchPercent,
            60,
        ]);
        result.Candidates[0].DownloadCount.ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_EqualMatchAndDownloads_OrdersByReleaseThenCandidateId()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(202, "en", 5, false, "Heat.1995.1080p.WEB-GROUP"),
                    new SubtitleCandidate(101, "en", 5, false, "Heat.1995.1080p.BluRay-GROUP"),
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ReleaseName).ShouldBe(
        [
            "Heat.1995.1080p.BluRay-GROUP",
            "Heat.1995.1080p.WEB-GROUP",
        ]);
    }

    [Fact]
    public async Task HandleAsync_Success_TagsTheProviderLookupActivity()
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler();
        using var ambient = StartActivity();
        using var capture = CaptureStoppedActivities(TelemetryConstants.SubtitleProviderLookup, 424242);

        // act
        await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(424242), "en"), CancellationToken.None);

        // assert
        searches.ShouldNotBeEmpty();
        var activity = capture.Stopped.ShouldHaveSingleItem();
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
        activity.GetTagItem(TelemetryConstants.OutcomeTagName).ShouldBe(TelemetryConstants.SucceededOutcome);
        ambient.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
    }

    [Fact]
    public async Task HandleAsync_Failure_TagsTheProviderLookupActivityAsAnError()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderFailureException("unusable search response"));
        var handler = CreateHandler();
        using var ambient = StartActivity();
        using var capture = CaptureStoppedActivities(TelemetryConstants.SubtitleProviderLookup, 424242);

        // act
        var act = () => handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(424242), "en"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        var activity = capture.Stopped.ShouldHaveSingleItem();
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
        activity.Status.ShouldBe(ActivityStatusCode.Error);
        activity.GetTagItem(TelemetryConstants.FailureCategoryTagName).ShouldBe(TelemetryConstants.FailedOutcome);
        ambient.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    public async Task HandleAsync_ExplicitHashEvidence_PublicFlagIsTrueOnlyWhenAffirmative(
        bool? explicitEvidence,
        bool scoringHashMatch)
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "en", 4, scoringHashMatch, "Heat.1995.1080p-GROUP")
                    {
                        ExplicitHashMatch = explicitEvidence,
                    },
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.HashMatch.ShouldBe(explicitEvidence == true);
        candidate.MatchPercent.ShouldBe(
            scoringHashMatch ? SubtitleMatchScorer.MovieHashMatchPercent : SubtitleMatchScorer.Score("Heat.1995.1080p", "Heat.1995.1080p-GROUP", false));
    }

    [Fact]
    public async Task HandleAsync_ProviderLookupSnapshot_IsReadOnceBeforeTheFanOut()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        var availability = new SubtitleProviderAvailability(
            "snapshot-provider",
            Enabled: true,
            Configured: true,
            UnsafeBaseUrl: false,
            [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear],
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1),
            SubtitleProviderState.Ok,
            SubtitleProviderReason.Ok);
        var registration = new SubtitleProviderRegistration(provider, availability, TimeProvider.System);
        var lookup = Substitute.For<SubtitleProviderLookup>(
            // ReSharper disable once RedundantExplicitArrayCreation // NSubstitute params object[] requires a typed array
            new ISubtitleProvider[] { provider },
            new[] { SubtitleProviderConfiguration.Usable("snapshot-provider", availability.Capabilities, TimeSpan.Zero) },
            Array.Empty<string>(),
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        lookup.Providers.Returns([registration]);
        var handler = new SearchSubtitlesQueryHandler(
            catalog,
            scanner,
            reader,
            provider,
            new SubtitleCandidateBinder(
                TimeProvider.System,
                new Random(20260304),
                () => TimeSpan.FromMinutes(5),
                () => 1000),
            OptionsFactory.Create(new SubtitlesOptions { SaveEnabled = true, PreferredLanguages = [] }),
            OptionsFactory.Create(ConfiguredProviderOptions()),
            new SubtitleLinkHostRefusals(),
            lookup);

        // act
        await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        _ = lookup.Received(1).Providers;
    }

    [Fact]
    public async Task HandleAsync_Success_ReportsPreparedAndCompletesTheProgressStream()
    {
        // arrange
        Arrange();
        RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler();
        var progress = new SubtitleSearchProgress();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = progress },
            CancellationToken.None);

        // assert
        var prepared = await progress.Prepared;
        prepared.ProviderCount.ShouldBe(1);
        prepared.Availability.Enabled.ShouldBeTrue();
        prepared.Availability.Reason.ShouldBe(string.Empty);
        var settlements = new List<SubtitleSearchSettlement>();
        await foreach (var reported in progress.Settlements)
        {
            settlements.Add(reported);
        }
        var settlement = settlements.ShouldHaveSingleItem();
        settlement.Outcome.State.ShouldBe(SubtitleProviderState.Ok);
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_MisconfiguredProvider_CompletesTheProgressStreamWithTheError()
    {
        // arrange
        Arrange();
        var handler = CreateHandler(providerConfigured: false);
        var progress = new SubtitleSearchProgress();

        // act
        var act = () => handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = progress },
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        var settlements = new List<SubtitleSearchSettlement>();
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(async () =>
        {
            await foreach (var reported in progress.Settlements)
            {
                settlements.Add(reported);
            }
        });
        settlements.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_HashOnlyCapabilities_SkipsTheTitleSearch()
    {
        // arrange
        Arrange();
        provider.DeclaredCapabilities.Returns([SubtitleSearchInputKind.MovieHash]);
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        var search = searches.ShouldHaveSingleItem();
        search.MovieHash.ShouldNotBeNullOrWhiteSpace();
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_MultipleUsableProviders_ReportsEachSettlementOnTheProgressStream()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        var capabilities = new[] { SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear };
        var lookup = Substitute.For<SubtitleProviderLookup>(
            // ReSharper disable once RedundantExplicitArrayCreation // NSubstitute params object[] requires a typed array
            new ISubtitleProvider[] { provider },
            new[]
            {
                SubtitleProviderConfiguration.Usable("first-provider", capabilities, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable("second-provider", capabilities, TimeSpan.Zero),
            },
            Array.Empty<string>(),
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        lookup.Providers.Returns(
        [
            UsableRegistration("first-provider", capabilities),
            UsableRegistration("second-provider", capabilities),
        ]);
        var handler = HandlerWithLookup(lookup);
        var progress = new SubtitleSearchProgress();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en") { Progress = progress },
            CancellationToken.None);

        // assert
        var prepared = await progress.Prepared;
        prepared.ProviderCount.ShouldBe(2);
        var settlements = new List<SubtitleSearchSettlement>();
        await foreach (var settlement in progress.Settlements)
        {
            settlements.Add(settlement);
        }
        settlements.Count.ShouldBe(2);
        settlements.ShouldAllBe(settlement => settlement.Outcome.State == SubtitleProviderState.Ok);
        result.ProviderOutcomes.Count.ShouldBe(2);
    }

    [Fact]
    public async Task HandleAsync_SingleUsableAmongSeveral_UsesTheLegacyPathAndCarriesBothOutcomes()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderFailureException("unusable search response"));
        var capabilities = new[] { SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear };
        var lookup = Substitute.For<SubtitleProviderLookup>(
            // ReSharper disable once RedundantExplicitArrayCreation // NSubstitute params object[] requires a typed array
            new ISubtitleProvider[] { provider },
            new[]
            {
                SubtitleProviderConfiguration.Usable("usable-provider", capabilities, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable("off-provider", capabilities, TimeSpan.Zero),
            },
            Array.Empty<string>(),
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        lookup.Providers.Returns(
        [
            UsableRegistration("usable-provider", capabilities),
            new SubtitleProviderRegistration(
                provider,
                new SubtitleProviderAvailability(
                    "off-provider",
                    Enabled: true,
                    Configured: false,
                    UnsafeBaseUrl: false,
                    capabilities,
                    TimeSpan.Zero,
                    TimeSpan.FromSeconds(1),
                    SubtitleProviderState.Off,
                    SubtitleProviderReason.ProviderNotConfigured),
                TimeProvider.System),
        ]);
        var handler = HandlerWithLookup(lookup);

        // act
        var exception = await Should.ThrowAsync<SubtitleProviderFailureException>(() => handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None));

        // assert
        SubtitleProviderOutcomeCarrier.TryRead(exception, out var outcomes).ShouldBeTrue();
        outcomes.Select(outcome => outcome.ProviderId).ShouldBe(["usable-provider", "off-provider"]);
        outcomes[0].State.ShouldBe(SubtitleProviderState.Failed);
        outcomes[0].Reason.ShouldBe(SubtitleProviderReason.ProviderUnavailable);
        outcomes[1].State.ShouldBe(SubtitleProviderState.Off);
    }

    [Fact]
    public async Task HandleAsync_MixedLanguageProviderResponse_KeepsOnlyTheSearchedLanguage()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "pt-BR", 5, false, "Heat.1995.1080p.BR-GROUP"),
                    new SubtitleCandidate(202, "ko", 900, false, "Heat.1995.1080p.KO-GROUP"),
                    new SubtitleCandidate(303, "en", 900, false, "Heat.1995.1080p.EN-GROUP"),
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.Select(candidate => candidate.ReleaseName).ShouldBe(["Heat.1995.1080p.BR-GROUP"]);
        result.Candidates.ShouldAllBe(candidate => candidate.Language == "pt-BR");
    }

    [Fact]
    public async Task HandleAsync_OpenSubtitlesCandidateInAnotherLanguage_IsDropped()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(202, "ko", 900, false, "Heat.1995.1080p.KO-GROUP")
                    {
                        ProviderId = "OpenSubtitles",
                    },
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_OpenSubtitlesCandidateResolvingToTheSearchedLanguage_KeepsItsGrouping()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "pob", 5, false, "Heat.1995.1080p.BR-A-GROUP")
                    {
                        ProviderId = "OpenSubtitles",
                    },
                    new SubtitleCandidate(303, " pb ", 6, false, "Heat.1995.1080p.BR-B-GROUP")
                    {
                        ProviderId = "OpenSubtitles",
                    },
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.Length.ShouldBe(2);
        result.Candidates.Select(candidate => candidate.ProviderId).ShouldBe(["OpenSubtitles", "OpenSubtitles"]);
        result.Candidates.ShouldAllBe(candidate => candidate.Language == "pt-BR");
    }

    [Fact]
    public async Task HandleAsync_OpenSubtitlesCandidateFailingCatalogResolution_IsDropped()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "Portuguese (BR)", 5, false, "Heat.1995.1080p.BR-GROUP")
                    {
                        ProviderId = "OpenSubtitles",
                    },
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("xx")]
    [InlineData("tlh")]
    public async Task HandleAsync_BlankOrUnknownCandidateLanguage_IsDropped(string reportedLanguage)
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, reportedLanguage, 5, false, "Heat.1995.1080p-GROUP")],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("PT-BR")]
    [InlineData("pt-br")]
    [InlineData(" pt-Br ")]
    public async Task HandleAsync_CaseDifferingCandidateLanguage_IsKeptThroughCatalogResolution(string reportedLanguage)
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, reportedLanguage, 5, false, "Heat.1995.1080p.BR-GROUP")],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldHaveSingleItem().Language.ShouldBe("pt-BR");
    }

    [Theory]
    [InlineData("pt-BR", "pt")]
    [InlineData("pt", "pt-BR")]
    [InlineData("pt", "pob")]
    public async Task HandleAsync_PortugueseAndBrazilianPortuguese_NeverMatchEachOther(
        string searchedLanguage,
        string reportedLanguage)
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, reportedLanguage, 5, false, "Heat.1995.1080p-GROUP")],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), searchedLanguage),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_KeptCandidate_RankedResultCarriesItsOwnCanonicalLanguage()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "pob", 5, false, "Heat.1995.1080p.BR-GROUP")],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldHaveSingleItem().Language.ShouldBe("pt-BR");
    }

    [Fact]
    public async Task HandleAsync_KeptCandidate_DownloadBindingCarriesItsOwnCanonicalLanguage()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "PT-br", 5, false, "Heat.1995.1080p.BR-GROUP")],
                SubtitleQuota.Unknown)));
        var binder = new SubtitleCandidateBinder(
            TimeProvider.System,
            new Random(20260304),
            () => TimeSpan.FromMinutes(5),
            () => 1000);
        var handler = CreateHandler(binder: binder);

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        var ranked = result.Candidates.ShouldHaveSingleItem();
        binder.TryResolve(ranked.CandidateId, new MovieId(MovieIdValue), out var binding).ShouldBeTrue();
        binding.Language.ShouldBe("pt-BR");
        binding.Language.ShouldBe(ranked.Language);
    }

    [Fact]
    public async Task HandleAsync_DroppedRows_PreserveValidResultsProviderStateAndQuota()
    {
        // arrange
        Arrange();
        var quota = new SubtitleQuota(7, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "pt-BR", 5, false, "Heat.1995.1080p.BR-GROUP"),
                    new SubtitleCandidate(202, "ko", 900, false, "Heat.1995.1080p.KO-GROUP"),
                ],
                quota)
            {
                ProviderId = "OpenSubtitles",
                ProviderOutcomes =
                [
                    new SubtitleProviderOutcome(
                        "OpenSubtitles", SubtitleProviderState.Ok, SubtitleProviderReason.Ok, quota),
                ],
            }));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.BR-GROUP");
        result.Quota.ShouldBe(quota);
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.Ok);
    }

    [Fact]
    public async Task HandleAsync_TerminalNotOfferedOnTheFirstInput_SettlesWithoutAnyLaterInput()
    {
        // arrange
        Arrange();
        provider.ProviderId.Returns("SubDL");
        var searches = RecordSearches(TerminalResult(SubtitleProviderReason.LanguageNotOffered));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "de"),
            CancellationToken.None);

        // assert
        var search = searches.ShouldHaveSingleItem();
        search.MovieHash.ShouldNotBeNullOrWhiteSpace();
        result.Candidates.ShouldBeEmpty();
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.LanguageNotOffered);
        outcome.Quota.ShouldBe(SubtitleQuota.Unknown);
    }

    [Fact]
    public async Task HandleAsync_TerminalMappedEmptyOkOnTheFirstInput_SettlesWithTheExistingOkReason()
    {
        // arrange
        Arrange();
        provider.ProviderId.Returns("SubDL");
        var searches = RecordSearches(TerminalResult(
            SubtitleProviderReason.Ok,
            new SubtitleQuota(5, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero))));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        _ = searches.ShouldHaveSingleItem();
        result.Candidates.ShouldBeEmpty();
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.Ok);
        outcome.Quota.ShouldBe(SubtitleQuota.Unknown);
    }

    [Fact]
    public async Task HandleAsync_ForeignTerminalEntry_KeepsTheProviderFallback()
    {
        // arrange
        Arrange();
        provider.ProviderId.Returns("SubDL");
        var searches = RecordSearches(TerminalResult(
            SubtitleProviderReason.LanguageNotOffered,
            providerId: "OpenSubtitles"));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "de"),
            CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        result.ProviderOutcomes.ShouldHaveSingleItem().Reason.ShouldBe(SubtitleProviderReason.Empty);
    }

    [Fact]
    public async Task HandleAsync_OrdinaryEmptyWithoutTerminalOutcome_KeepsTheProviderFallback()
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown)
        {
            ProviderId = "OpenSubtitles",
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome(
                    "OpenSubtitles", SubtitleProviderState.Ok, SubtitleProviderReason.Empty, SubtitleQuota.Unknown),
            ],
        });
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        searches[1].MovieHash.ShouldBeNull();
        searches[1].Title.ShouldBe("Heat");
        result.ProviderOutcomes.ShouldHaveSingleItem().Reason.ShouldBe(SubtitleProviderReason.Empty);
    }

    [Fact]
    public async Task HandleAsync_TerminalEntryWithAFailureState_DoesNotEndTheRegistration()
    {
        // arrange
        Arrange();
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown)
        {
            ProviderId = "OpenSubtitles",
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome(
                    "OpenSubtitles",
                    SubtitleProviderState.Failed,
                    SubtitleProviderReason.ProviderUnavailable,
                    SubtitleQuota.Unknown),
            ],
        });
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        result.ProviderOutcomes.ShouldHaveSingleItem().Reason.ShouldBe(SubtitleProviderReason.Empty);
    }

    [Fact]
    public async Task HandleAsync_MappedNonemptyExplicitOkEntry_RetainsItsCandidatesAndQuota()
    {
        // arrange
        Arrange();
        var quota = new SubtitleQuota(11, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        var searches = RecordSearches(new SubtitleSearchResult(
            [new SubtitleCandidate(101, "pt-BR", 5, true, "Heat.1995.1080p.BR-GROUP")],
            quota)
        {
            ProviderId = "SubDL",
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome("SubDL", SubtitleProviderState.Ok, SubtitleProviderReason.Ok, quota),
            ],
        });
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "pt-BR"),
            CancellationToken.None);

        // assert
        searches.ShouldNotBeEmpty();
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.BR-GROUP");
        result.Quota.ShouldBe(quota);
        result.ProviderOutcomes.ShouldHaveSingleItem().Reason.ShouldBe(SubtitleProviderReason.Ok);
    }

    [Fact]
    public async Task HandleAsync_TerminalNotOffered_ReachesTheExistingLastObservationPath()
    {
        // arrange
        Arrange();
        var capabilities = new[] { SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear };
        provider.ProviderId.Returns("SubDL");
        provider.DeclaredCapabilities.Returns(capabilities);
        var searches = RecordSearches(TerminalResult(SubtitleProviderReason.LanguageNotOffered));
        var lookup = new SubtitleProviderLookup(
            // ReSharper disable once RedundantExplicitArrayCreation // IEnumerable<ISubtitleProvider> requires a typed array
            new ISubtitleProvider[] { provider },
            [SubtitleProviderConfiguration.Usable("SubDL", capabilities, TimeSpan.Zero)],
            Array.Empty<string>(),
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        var handler = HandlerWithLookup(lookup);

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "de"),
            CancellationToken.None);

        // assert
        _ = searches.ShouldHaveSingleItem();
        result.Candidates.ShouldBeEmpty();
        var observation = lookup.LastObservation("SubDL").ShouldNotBeNull();
        observation.Outcome.State.ShouldBe(SubtitleProviderState.Ok);
        observation.Outcome.Reason.ShouldBe(SubtitleProviderReason.LanguageNotOffered);
        observation.Outcome.Quota.ShouldBe(SubtitleQuota.Unknown);
    }

    [Fact]
    public async Task HandleAsync_NoUsableHash_SkipsTheExactStageAndRunsTheBroadStage()
    {
        // arrange
        Arrange();
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(new MemoryStream([]));
        var searches = RecordSearches(new SubtitleSearchResult([], SubtitleQuota.Unknown));
        var handler = CreateHandler();

        // act
        await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        var search = searches.ShouldHaveSingleItem();
        search.MovieHash.ShouldBeNull();
        search.Title.ShouldBe("Heat");
    }

    [Fact]
    public async Task HandleAsync_WrongLanguageOnlyExactStage_FallsThroughToTheBroadStage()
    {
        // arrange
        Arrange();
        var searches = new List<SubtitleSearch>();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var search = callInfo.Arg<SubtitleSearch>();
                searches.Add(search);
                return Task.FromResult(new SubtitleSearchResult(
                    search.MovieHash is not null
                        ? [new SubtitleCandidate(1, "ko", 900, false, "Heat.1995.1080p.KO-GROUP")]
                        : [new SubtitleCandidate(2, "en", 5, false, "Heat.1995.1080p.EN-GROUP")],
                    SubtitleQuota.Unknown));
            });
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        searches.Count.ShouldBe(2);
        searches[0].MovieHash.ShouldNotBeNullOrWhiteSpace();
        searches[1].Title.ShouldBe("Heat");
        result.Candidates.ShouldHaveSingleItem().ReleaseName.ShouldBe("Heat.1995.1080p.EN-GROUP");
    }

    [Fact]
    public async Task HandleAsync_TiesOnEveryRankKey_KeepTheInputOrder()
    {
        // arrange
        Arrange();
        var binder = new SubtitleCandidateBinder(
            TimeProvider.System,
            new Random(20260304),
            () => TimeSpan.FromMinutes(5),
            () => 1000);
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(701, "en", 5, true, "Heat.1995.1080p-GROUP") { ExplicitHashMatch = true },
                    new SubtitleCandidate(702, "en", 5, true, "Heat.1995.1080p-GROUP") { ExplicitHashMatch = true },
                ],
                SubtitleQuota.Unknown)));
        var handler = CreateHandler(binder: binder);

        // act
        var result = await handler.HandleAsync(new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"), CancellationToken.None);

        // assert
        result.Candidates.Length.ShouldBe(2);
        var fileIds = new List<long>();
        foreach (var candidate in result.Candidates)
        {
            binder.TryResolve(candidate.CandidateId, new MovieId(MovieIdValue), out var binding).ShouldBeTrue();
            fileIds.Add(binding.Candidate.FileId);
        }

        fileIds.ShouldBe([701, 702]);
    }

    [Fact]
    public async Task HandleAsync_LegacyPartialRows_ReturnWithTheClassifiedOutcomeAfterALaterStageFailure()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => string.IsNullOrWhiteSpace(callInfo.Arg<SubtitleSearch>().MovieHash)
                ? Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure"))
                : Task.FromResult(new SubtitleSearchResult(
                    [new SubtitleCandidate(101, "en", 4, true, "Heat.1995.1080p.EXACT-GROUP") { ExplicitHashMatch = true }],
                    SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.ReleaseName.ShouldBe("Heat.1995.1080p.EXACT-GROUP");
        candidate.HashMatch.ShouldBeTrue();
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Failed);
        outcome.Reason.ShouldBe(SubtitleProviderReason.ProviderUnavailable);
    }

    [Fact]
    public async Task HandleAsync_LegacyZeroRows_MultipleFailures_KeepThePrecedenceOutcomeAndItsException()
    {
        // arrange
        Arrange();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => string.IsNullOrWhiteSpace(callInfo.Arg<SubtitleSearch>().MovieHash)
                ? Task.FromException<SubtitleSearchResult>(
                    new SubtitleQuotaExceededException(TimeSpan.FromSeconds(12)))
                : Task.FromException<SubtitleSearchResult>(new SubtitleProviderFailureException("upstream failure")));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new SearchSubtitlesQuery(new MovieId(MovieIdValue), "en"),
            CancellationToken.None);

        // assert
        var failure = await Should.ThrowAsync<SubtitleSearchRateLimitedException>(act);
        SubtitleProviderOutcomeCarrier.TryRead(failure, out var outcomes).ShouldBeTrue();
        var outcome = outcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Quota);
        outcome.Reason.ShouldBe(SubtitleProviderReason.SearchRateLimited);
    }

    private static SubtitleSearchResult TerminalResult(
        SubtitleProviderReason reason,
        SubtitleQuota? quota = null,
        string providerId = "SubDL") =>
        new([], SubtitleQuota.Unknown)
        {
            ProviderId = providerId,
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome(
                    providerId, SubtitleProviderState.Ok, reason, quota ?? SubtitleQuota.Unknown),
            ],
        };

    private SubtitleProviderRegistration UsableRegistration(
        string providerId,
        IReadOnlyList<SubtitleSearchInputKind> capabilities) =>
        new(
            provider,
            new SubtitleProviderAvailability(
                providerId,
                Enabled: true,
                Configured: true,
                UnsafeBaseUrl: false,
                capabilities,
                TimeSpan.Zero,
                TimeSpan.FromSeconds(1),
                SubtitleProviderState.Ok,
                SubtitleProviderReason.Ok),
            TimeProvider.System);

    private SearchSubtitlesQueryHandler HandlerWithLookup(SubtitleProviderLookup lookup) =>
        new(
            catalog,
            scanner,
            reader,
            provider,
            new SubtitleCandidateBinder(
                TimeProvider.System,
                new Random(20260304),
                () => TimeSpan.FromMinutes(5),
                () => 1000),
            OptionsFactory.Create(new SubtitlesOptions
            {
                SaveEnabled = true,
                PreferredLanguages = [],
            }),
            OptionsFactory.Create(ConfiguredProviderOptions()),
            new SubtitleLinkHostRefusals(),
            lookup);

    private static Activity StartActivity() => new Activity("test").Start();

    private static ActivityCapture CaptureStoppedActivities(string operationName, int movieId)
    {
        var stopped = new List<Activity>();
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == TelemetryConstants.ActivitySourceName,
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.OperationName == operationName
                    && Equals(activity.GetTagItem(TelemetryConstants.MovieId), movieId))
                {
                    lock (stopped)
                    {
                        stopped.Add(activity);
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        return new ActivityCapture(listener, stopped);
    }

    private sealed class ActivityCapture(ActivityListener listener, List<Activity> stopped) : IDisposable
    {
        public List<Activity> Stopped { get; } = stopped;

        public void Dispose() => listener.Dispose();
    }

    private List<SubtitleSearch> RecordSearches(SubtitleSearchResult result)
    {
        var searches = new List<SubtitleSearch>();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                searches.Add(callInfo.Arg<SubtitleSearch>());
                return Task.FromResult(result);
            });
        return searches;
    }

    private void Arrange()
    {
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            new MovieId(MovieIdValue),
            "Heat",
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(
            new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(new MemoryStream(new byte[MovieHash.MinimumEligibleLength * 2]));
    }

    private SearchSubtitlesQueryHandler CreateHandler(
        bool saveEnabled = true,
        string[]? preferredLanguages = null,
        bool providerConfigured = true,
        SubtitleLinkHostRefusals? refusals = null,
        SubtitleCandidateBinder? binder = null) =>
        new(
            catalog,
            scanner,
            reader,
            provider,
            binder ?? new SubtitleCandidateBinder(
                TimeProvider.System,
                new Random(20260304),
                () => TimeSpan.FromMinutes(5),
                () => 1000),
            OptionsFactory.Create(new SubtitlesOptions
            {
                SaveEnabled = saveEnabled,
                PreferredLanguages = preferredLanguages ?? [],
            }),
            providerConfigured ? OptionsFactory.Create(ConfiguredProviderOptions()) : UnconfiguredProviderOptions(),
            refusals ?? new SubtitleLinkHostRefusals());

    private static ProviderOptionsAccessor UnconfiguredProviderOptions()
    {
        var options = Substitute.For<ProviderOptionsAccessor>();
        options.Value.Returns(_ => throw new Microsoft.Extensions.Options.OptionsValidationException(
            SubtitleProviderOptions.SectionName,
            typeof(SubtitleProviderOptions),
            ["The ApiKey field must be provided."]));
        return options;
    }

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
}

public sealed class SearchSubtitlesQueryHandlerLanguagePropertyTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";

    private static readonly string[] SampleAliases = ["pob", "pb", "por", "eng", "spa", "kor", "fre", "ger"];

    private static readonly string[] UnresolvableLanguages =
        [string.Empty, " ", "   ", "xx", "xx-YY", "tlh", "Portuguese (BR)"];

    private static string[] CanonicalCodes =>
        [.. SupportedSubtitleLanguages.All.Select(language => language.Code)];

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Handle_GeneratedReportedLanguages_KeepsExactlyTheCandidatesResolvingToTheSearchedLanguage(
        int searchedSeed,
        int[]? reportedSeeds)
    {
        // arrange
        var searched = CanonicalCode(searchedSeed);
        var reported = ReportedLanguages(reportedSeeds ?? []);

        // act
        var result = Handle(searched, reported);

        // assert
        var expected = reported.Select(language => ResolvesTo(language, searched)).ToArray();
        var kept = result.Candidates.Select(candidate => Slot(candidate.ReleaseName)).ToArray();
        return result.Candidates.Length == expected.Count(keep => keep)
            && Enumerable.Range(0, expected.Length).All(index => kept.Contains(index) == expected[index]);
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Handle_KeptCandidates_AllCarryTheSearchedCanonicalLanguage(int searchedSeed, int[]? reportedSeeds)
    {
        // arrange
        var searched = CanonicalCode(searchedSeed);

        // act
        var result = Handle(searched, ReportedLanguages(reportedSeeds ?? []));

        // assert
        return result.Candidates.All(candidate => candidate.Language == searched);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Handle_CandidatesAlreadyInTheSearchedCanonicalLanguage_KeepsEveryOne(
        int searchedSeed,
        int[]? variantSeeds)
    {
        // arrange
        var searched = CanonicalCode(searchedSeed);
        var variants = variantSeeds ?? [];
        var reported = variants.Select(seed => SearchedVariant(searched, seed)).ToArray();

        // act
        var result = Handle(searched, reported);

        // assert
        return result.Candidates.Length == reported.Length
            && result.Candidates.All(candidate => candidate.Language == searched)
            && result.Candidates.Select(candidate => Slot(candidate.ReleaseName)).Order().SequenceEqual(
                Enumerable.Range(0, reported.Length));
    }

    private static SearchSubtitlesResult Handle(string searchedLanguage, IReadOnlyList<string> reportedLanguages)
    {
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            new MovieId(MovieIdValue),
            "Heat",
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));

        var scanner = Substitute.For<IMediaLibraryScanner>();
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(
            new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));

        var reader = Substitute.For<ILibraryFileReader>();
        reader.OpenRead(Arg.Any<LibraryPath>())
            .Returns(_ => new MemoryStream(new byte[MovieHash.MinimumEligibleLength * 2]));

        var candidates = reportedLanguages
            .Select((language, index) => new SubtitleCandidate(
                1000 + index,
                language,
                DownloadCount: 5,
                MatchesMovieHash: false,
                ReleaseName: SlotName(index)))
            .ToArray();
        var provider = Substitute.For<ISubtitleProvider>();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new SubtitleSearchResult(candidates, SubtitleQuota.Unknown)));

        var handler = new SearchSubtitlesQueryHandler(
            catalog,
            scanner,
            reader,
            provider,
            new SubtitleCandidateBinder(
                TimeProvider.System,
                new Random(20260304),
                () => TimeSpan.FromMinutes(5),
                () => 1000),
            OptionsFactory.Create(new SubtitlesOptions
            {
                SaveEnabled = true,
                PreferredLanguages = [],
            }),
            OptionsFactory.Create(new SubtitleProviderOptions
            {
                ApiKey = "sentinel-key",
                UserAgent = "LamuFlix/test",
                BaseUrl = "https://api.opensubtitles.invalid",
                DownloadAllowedHosts = ["dl.opensubtitles.invalid"],
                DownloadLinkHost = "dl.opensubtitles.invalid",
                MaxDownloadBytes = 4096,
                RequestTimeout = TimeSpan.FromSeconds(5),
            }),
            new SubtitleLinkHostRefusals());

        return Task
            .Run(() => handler.HandleAsync(
                new SearchSubtitlesQuery(new MovieId(MovieIdValue), searchedLanguage),
                CancellationToken.None))
            .GetAwaiter()
            .GetResult();
    }

    private static bool ResolvesTo(string reportedLanguage, string searched) =>
        SupportedSubtitleLanguages.TryResolve(reportedLanguage, out var resolved)
        && string.Equals(resolved.Code, searched, StringComparison.Ordinal);

    private static string CanonicalCode(int seed) => CanonicalCodes[PositiveModulo(seed, CanonicalCodes.Length)];

    private static IReadOnlyList<string> ReportedLanguages(IReadOnlyList<int> seeds) =>
        [.. seeds.Select(ReportedLanguage)];

    private static string ReportedLanguage(int seed) => PositiveModulo(seed, 7) switch
    {
        0 => CanonicalCode(seed / 7),
        1 => CanonicalCode(seed / 7).ToUpperInvariant(),
        2 => $"  {CanonicalCode(seed / 7).ToLowerInvariant()}\t",
        3 => SampleAliases[PositiveModulo(seed / 7, SampleAliases.Length)],
        4 => SampleAliases[PositiveModulo(seed / 7, SampleAliases.Length)].ToUpperInvariant(),
        5 => UnresolvableLanguages[PositiveModulo(seed / 7, UnresolvableLanguages.Length)],
        _ => CanonicalCode((PositiveModulo(seed / 7, CanonicalCodes.Length) + 1) % CanonicalCodes.Length),
    };

    private static string SearchedVariant(string canonical, int seed) => PositiveModulo(seed, 3) switch
    {
        0 => canonical,
        1 => canonical.ToUpperInvariant(),
        _ => $"  {canonical.ToLowerInvariant()} ",
    };

    private static string SlotName(int index) => $"Heat.1995.1080p.SLOT{index:D2}";

    private static int Slot(string releaseName) =>
        int.Parse(releaseName[^2..], System.Globalization.CultureInfo.InvariantCulture);

    private static int PositiveModulo(int value, int divisor) => ((value % divisor) + divisor) % divisor;
}
