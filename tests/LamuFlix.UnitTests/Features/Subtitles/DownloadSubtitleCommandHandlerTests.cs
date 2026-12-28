using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class DownloadSubtitleCommandHandlerTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string ReleaseName = "Heat.1995.1080p.BluRay-GROUP";
    private static readonly byte[] SidcarPayload = "1\n00:00:01,000 --> 00:00:02,000\nhello subtitle\n"u8.ToArray();
    private const string FullVideoPath = @"C:\library\Heat (1995)\Heat.1995.1080p.mkv";
    private const string FullSubtitlePath = @"C:\library\Heat (1995)\Subs\Heat.1995.1080p-en.srt";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly ILibraryFileReader reader = Substitute.For<ILibraryFileReader>();
    private readonly ISubtitleSidecarStore store = Substitute.For<ISubtitleSidecarStore>();
    private readonly ISubtitleProvider provider = Substitute.For<ISubtitleProvider>();
    private readonly ISubtitleDownloadRecordStore downloadRecords = Substitute.For<ISubtitleDownloadRecordStore>();
    private readonly SubtitleCandidateBinder binder = new(
        TimeProvider.System,
        new Random(20261112),
        () => TimeSpan.FromMinutes(5),
        () => 1000);

    [Fact]
    public async Task HandleAsync_NullCommand_ThrowsArgumentNullException()
    {
        // arrange
        var handler = CreateHandler();

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => handler.HandleAsync(null!, CancellationToken.None);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Fact]
    public async Task HandleAsync_MissingMovie_ThrowsMovieNotFoundBeforeAnythingElse()
    {
        // arrange
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), "0123456789abcdef0123456789abcdef"),
            CancellationToken.None);

        // assert
        var missingMovie = await Should.ThrowAsync<SubtitleMovieNotFoundException>(act);
        missingMovie.Message.ShouldBe("The movie is not present in the library.");
        await store.DidNotReceiveWithAnyArgs().EnsurePublishableAsync(
            Arg.Any<LibraryPath>(), Arg.Any<string>(), TestContext.Current.CancellationToken);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ffffffffffffffffffffffffffffffff")]
    public async Task HandleAsync_UnknownOrStaleCandidate_ThrowsStaleCandidateBeforePaidCall(string? candidateId)
    {
        // arrange
        Arrange();
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var staleCandidate = await Should.ThrowAsync<SubtitleStaleCandidateException>(act);
        staleCandidate.Message.ShouldBe("The selected subtitle candidate expired or does not belong to this movie.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_CandidateIssuedForAnotherMovie_ThrowsStaleCandidateBeforePaidCall()
    {
        // arrange
        Arrange();
        var foreignCandidateId = binder.Issue(
            new MovieId(MovieIdValue + 1), "en", Candidate(), ReleaseName, SubtitleQuota.Unknown);
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), foreignCandidateId),
            CancellationToken.None);

        // assert
        var foreignCandidate = await Should.ThrowAsync<SubtitleStaleCandidateException>(act);
        foreignCandidate.Message.ShouldBe("The selected subtitle candidate expired or does not belong to this movie.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ReadOnlyLibrary_ThrowsReadOnlyBeforeProviderConfigAndPaidCall()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        var handler = CreateHandler(saveEnabled: false, providerConfigured: false);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var readOnly = await Should.ThrowAsync<SubtitleReadOnlyLibraryException>(act);
        readOnly.Message.ShouldBe("Subtitle downloads are disabled for this library.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_MissingProviderConfiguration_ThrowsProviderNotConfiguredBeforePaidCall()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        var handler = CreateHandler(providerConfigured: false);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var notConfigured = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        notConfigured.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ContainmentRefusal_ThrowsAccessDeniedBeforePaidCall()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        store.EnsurePublishableAsync(Arg.Any<LibraryPath>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new LibraryFileAccessDeniedException("outside the authorized library root"));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_KnownZeroQuota_RefusesBeforeThePaidCall()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate(quota: new SubtitleQuota(0, null));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var exhausted = await Should.ThrowAsync<SubtitleDownloadQuotaExhaustedException>(act);
        exhausted.Quota.RemainingDownloads.ShouldBe(0);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(7)]
    public async Task HandleAsync_UnknownOrPositiveLastKnownQuota_ProceedsAfterPrechecks(int? remaining)
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate(quota: new SubtitleQuota(remaining, null));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, new SubtitleQuota(remaining, null))));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Language.ShouldBe("en");
        result.Quota.ShouldBe(new SubtitleQuota(remaining, null));
        await provider.ReceivedWithAnyArgs(1).DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_InvalidSrtPayload_ThrowsProviderFailureBeforeStaging()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload("<html>not a subtitle</html>"u8.ToArray(), SubtitleQuota.Unknown)));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var invalidPayload = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        invalidPayload.Message.ShouldBe("The downloaded subtitle is not a valid SRT document.");
        await store.DidNotReceiveWithAnyArgs().PublishToSubsAsync(
            Arg.Any<LibraryPath>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<int>(),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_OversizePayload_ThrowsProviderFailureBeforeStaging()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(new byte[16], SubtitleQuota.Unknown)));
        var handler = CreateHandler(maxDownloadBytes: 8);
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // act + assert
        var oversize = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        oversize.Message.ShouldBe("The downloaded subtitle exceeds the configured size bound.");
        await store.DidNotReceiveWithAnyArgs().PublishToSubsAsync(
            Arg.Any<LibraryPath>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<int>(),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ValidCandidate_PublishesWithConfiguredAttemptsAndReturnsTrack()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate(quota: new SubtitleQuota(5, null));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, new SubtitleQuota(4, null))));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));
        var handler = CreateHandler(maxAttempts: 37);

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Language.ShouldBe("en");
        result.Track.Label.ShouldBe("English");
        result.Track.IsDefault.ShouldBeFalse();
        result.Track.Id.ShouldNotBeNullOrWhiteSpace();
        result.Quota.RemainingDownloads.ShouldBe(4);
        await store.Received(1).PublishToSubsAsync(
            Arg.Any<LibraryPath>(),
            PrimaryFileName,
            "en",
            Arg.Any<ReadOnlyMemory<byte>>(),
            37,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_AttemptCeilingExhausted_ThrowsReadOnlyLibrary()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.AttemptsExhausted()));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var ceiling = await Should.ThrowAsync<SubtitleReadOnlyLibraryException>(act);
        ceiling.Message.ShouldBe("The subtitle could not be published to the Subs folder within the configured attempt ceiling.");
    }

    [Fact]
    public async Task HandleAsync_ProviderTimeoutDuringDownload_PropagatesTheTypedTimeout()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderTimeoutException());
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderTimeoutException>(act);
        await provider.ReceivedWithAnyArgs(1).DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_CallerCancellation_PropagatesAndIsNotATimeout()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns<Task<SubtitleDownload>>(callInfo =>
            {
                callInfo.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown));
            });
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            token);

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task HandleAsync_RecordedLinkHostRefusal_ThrowsProviderNotConfiguredBeforePaidCall()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        var refusals = new SubtitleLinkHostRefusals();
        refusals.TryRecord("bad.example");
        var handler = CreateHandler(refusals: refusals);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var notConfigured = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        notConfigured.Message.ShouldContain("bad.example");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ProviderRefusedLinkHost_RethrowsAndLeavesTheLatchToTheProvider()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        var refusal = SubtitleProviderFailureException.ForRefusedLinkHost("bad.example");
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(refusal);
        var refusals = new SubtitleLinkHostRefusals();
        var handler = CreateHandler(refusals: refusals);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var thrown = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        thrown.ShouldBeSameAs(refusal);
        refusals.TryGetRefused(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task HandleAsync_ProviderFailureWithoutRefusedHost_RethrowsAndRecordsNothing()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleProviderFailureException("x"));
        var refusals = new SubtitleLinkHostRefusals();
        var handler = CreateHandler(refusals: refusals);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        refusals.TryGetRefused(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task HandleAsync_ProviderQuotaExceeded_DuringDownload_PropagatesTheTypedFailure()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SubtitleQuotaExceededException(TimeSpan.FromSeconds(30)));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleQuotaExceededException>(act);
    }

    [Fact]
    public async Task HandleAsync_ExpiredCandidate_ThrowsStaleCandidateWithoutPaidCall()
    {
        // arrange
        Arrange();
        var clock = new MutableTimeProvider(DateTimeOffset.UnixEpoch);
        var expiringBinder = new SubtitleCandidateBinder(
            clock,
            new Random(20261112),
            () => TimeSpan.FromMinutes(5),
            () => 1000);
        var candidateId = expiringBinder.Issue(
            new MovieId(MovieIdValue), "en", Candidate(), ReleaseName, SubtitleQuota.Unknown);
        var handler = CreateHandler(expiringBinder);

        // act
        clock.Advance(TimeSpan.FromMinutes(6));
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var expiredCandidate = await Should.ThrowAsync<SubtitleStaleCandidateException>(act);
        expiredCandidate.Message.ShouldBe("The selected subtitle candidate expired or does not belong to this movie.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_ExactBoundaryPayload_AcceptsTheConfiguredMaximum()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(new byte[8], SubtitleQuota.Unknown)));
        var handler = CreateHandler(maxDownloadBytes: 8);
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // act + assert
        var boundary = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        boundary.Message.ShouldBe("The downloaded subtitle is not a valid SRT document.");
    }

    [Fact]
    public async Task HandleAsync_EmptyPayload_RefusesTheSizeBound()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown)));
        var handler = CreateHandler();
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // act + assert
        var empty = await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        empty.Message.ShouldBe("The downloaded subtitle exceeds the configured size bound.");
    }

    [Fact]
    public async Task HandleAsync_PublishedDefaultMarker_ReturnsDefaultTrack()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        const string publishedFileName = "Heat.1995.1080p.default.srt";
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published(publishedFileName)));
        reader.EnumerateFiles(Arg.Any<LibraryPath>()).Returns([$"Subs/{publishedFileName}"]);
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Label.ShouldBe("Default");
        result.Track.Language.ShouldBe("und");
        result.Track.IsDefault.ShouldBeTrue();
    }

    [Fact]
    public async Task HandleAsync_ValidCandidate_AuthorizesTheLibraryFolder()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));
        var handler = CreateHandler();

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        reader.Received(1).AuthorizeFolder(new LibraryPath(MovieFolder));
    }

    [Fact]
    public async Task HandleAsync_Success_LogsTheMovieIdAndLanguage()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));
        var recording = new RecordingLogger();
        var handler = CreateHandler(logger: recording);

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var entry = recording.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.Message.ShouldContain(MovieIdValue.ToString());
        entry.Message.ShouldContain("en");
    }

    [Fact]
    public async Task HandleAsync_Success_StartsTimingMeasurementForPublishedTrack()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        ArrangeDownload();
        ArrangePublication();
        reader.ResolveFilePath(new LibraryPath($"{MovieFolder}/{PrimaryFileName}")).Returns(FullVideoPath);
        reader.ResolveFilePath(new LibraryPath($"{MovieFolder}/Subs/Heat.1995.1080p-en.srt")).Returns(FullSubtitlePath);
        var timing = Substitute.For<ISubtitleTimingService>();
        timing.GetOrStart(Arg.Any<string>(), Arg.Any<string>())
            .Returns(new SubtitleTimingState(SubtitleTimingStatus.Measuring, 0));
        var handler = CreateHandler(timing: timing);

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        timing.Received(1).GetOrStart(FullVideoPath, FullSubtitlePath);
    }

    [Fact]
    public async Task HandleAsync_TimingStartFails_DownloadStillSucceeds()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        ArrangeDownload();
        ArrangePublication();
        reader.ResolveFilePath(Arg.Any<LibraryPath>()).Returns(FullVideoPath);
        var timing = Substitute.For<ISubtitleTimingService>();
        timing.GetOrStart(Arg.Any<string>(), Arg.Any<string>()).Throws(new InvalidOperationException("timing unavailable"));
        var handler = CreateHandler(timing: timing);

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Label.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task HandleAsync_TimingPathResolveFails_DownloadStillSucceeds()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        ArrangeDownload();
        ArrangePublication();
        reader.ResolveFilePath(Arg.Any<LibraryPath>()).Throws(new NotFoundException());
        var timing = Substitute.For<ISubtitleTimingService>();
        var handler = CreateHandler(timing: timing);

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Label.ShouldBe("English");
        timing.DidNotReceiveWithAnyArgs().GetOrStart(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task HandleAsync_Success_TagsTheDownloadActivity()
    {
        // arrange
        Arrange();
        var candidateId = binder.Issue(new MovieId(424242), "en", Candidate(), ReleaseName, SubtitleQuota.Unknown);
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));
        var handler = CreateHandler();
        using var ambient = StartActivity();
        var stopped = CaptureStoppedActivities(TelemetryConstants.SubtitleDownload, 424242);

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(424242), candidateId),
            CancellationToken.None);

        // assert
        var activity = stopped.ShouldHaveSingleItem();
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
        activity.GetTagItem(TelemetryConstants.OutcomeTagName).ShouldBe(TelemetryConstants.SucceededOutcome);
        ambient.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
    }

    [Fact]
    public async Task HandleAsync_ContainmentRefusal_TagsTheDownloadActivityAsAnError()
    {
        // arrange
        Arrange();
        var candidateId = binder.Issue(new MovieId(424242), "en", Candidate(), ReleaseName, SubtitleQuota.Unknown);
        store.EnsurePublishableAsync(Arg.Any<LibraryPath>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new LibraryFileAccessDeniedException("outside the authorized library root"));
        var handler = CreateHandler();
        using var ambient = StartActivity();
        var stopped = CaptureStoppedActivities(TelemetryConstants.SubtitleDownload, 424242);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(424242), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        var activity = stopped.ShouldHaveSingleItem();
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
        activity.Status.ShouldBe(ActivityStatusCode.Error);
        activity.GetTagItem(TelemetryConstants.FailureCategoryTagName).ShouldBe(TelemetryConstants.DeniedOutcome);
        ambient.GetTagItem(TelemetryConstants.MovieId).ShouldBe(424242);
    }

    [Fact]
    public async Task HandleAsync_CandidateBoundToBeta_UsesOnlyBetaThroughTheLookup()
    {
        // arrange
        Arrange();
        ArrangePublication();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Beta", FileReference = "shared-reference" },
            ReleaseName);
        var handler = CreateHandler(lookup: Lookup(alpha, beta));

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await beta.Received(1).DownloadAsync(
            Arg.Is<SubtitleCandidate>(candidate =>
                candidate.ProviderId == "Beta" && candidate.FileReference == "shared-reference"),
            Arg.Any<CancellationToken>());
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_IdenticalReferencesFromTwoProviders_StayBoundToTheirIssuer()
    {
        // arrange
        Arrange();
        ArrangePublication();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var lookup = Lookup(alpha, beta);
        var shared = Candidate() with { FileReference = "the-same-file-reference" };
        var alphaId = binder.Issue(
            new MovieId(MovieIdValue), "en", shared with { ProviderId = "Alpha" }, ReleaseName);
        var betaId = binder.Issue(
            new MovieId(MovieIdValue), "en", shared with { ProviderId = "Beta" }, ReleaseName);
        var handler = CreateHandler(lookup: lookup);

        // act
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), betaId),
            CancellationToken.None);
        await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), alphaId),
            CancellationToken.None);

        // assert
        await alpha.Received(1).DownloadAsync(
            Arg.Is<SubtitleCandidate>(candidate => candidate.ProviderId == "Alpha"),
            Arg.Any<CancellationToken>());
        await beta.Received(1).DownloadAsync(
            Arg.Is<SubtitleCandidate>(candidate => candidate.ProviderId == "Beta"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_CandidateBoundToAnUnknownProvider_DoesNotDownload()
    {
        // arrange
        Arrange();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Gamma" },
            ReleaseName);
        var handler = CreateHandler(lookup: Lookup(alpha, beta));

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await beta.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_BoundProviderNotConfiguredOrUnusable_RefusesDespiteUsableSibling(
        bool unsafeProvider)
    {
        // arrange
        Arrange();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var broken = unsafeProvider
            ? SubtitleProviderConfiguration.Unsafe("Alpha", SubtitleSearchCapabilities.All)
            : new SubtitleProviderConfiguration(
                "Alpha",
                Enabled: true,
                Configured: false,
                UnsafeBaseUrl: false,
                SubtitleSearchCapabilities.All,
                TimeSpan.Zero);
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha" },
            ReleaseName);
        var handler = CreateHandler(lookup: Lookup(alpha, beta, broken));

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var notConfigured = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        notConfigured.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await beta.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_MissingPrimaryVideo_ThrowsMovieNotFound()
    {
        // arrange
        Arrange();
        var candidateId = IssueCandidate();
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Throws(new InvalidTransitionException("scan"));
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var missingVideo = await Should.ThrowAsync<SubtitleMovieNotFoundException>(act);
        missingVideo.Message.ShouldBe("The movie has no primary video file.");
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_BlankBoundProviderId_FallsBackToTheLegacyProvider()
    {
        // arrange
        Arrange();
        ArrangePublication();
        var candidateId = IssueCandidate();
        provider.ProviderId.Returns("Alpha");
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        var handler = CreateHandler(lookup: Lookup(Provider("Alpha"), Provider("Beta")));

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Language.ShouldBe("en");
    }

    [Fact]
    public async Task HandleAsync_ProviderIdentityMismatch_ThrowsStaleCandidate()
    {
        // arrange
        Arrange();
        var alpha = Provider("Alpha");
        var betaGamma = Provider("Beta");
        var lookup = new SubtitleProviderLookup(
            [alpha, betaGamma],
            [
                SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable("Beta", SubtitleSearchCapabilities.All, TimeSpan.Zero),
            ],
            ["Alpha", "Beta"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        betaGamma.ProviderId.Returns("Gamma");
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Beta" },
            ReleaseName);
        var handler = CreateHandler(lookup: lookup);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var stale = await Should.ThrowAsync<SubtitleStaleCandidateException>(act);
        stale.Message.ShouldBe("The selected subtitle candidate expired or does not belong to this movie.");
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await betaGamma.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RecordedLinkHostRefusalWithLookup_ThrowsBeforeReserve()
    {
        // arrange
        Arrange();
        ArrangePublication();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha" },
            ReleaseName);
        var refusals = new SubtitleLinkHostRefusals();
        refusals.TryRecord("bad.example");
        var handler = CreateHandler(lookup: Lookup(alpha, beta), refusals: refusals);

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        var notConfigured = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        notConfigured.Message.ShouldContain("bad.example");
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await beta.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_CancelledReservationWithLookup_ThrowsBeforeDownload()
    {
        // arrange
        Arrange();
        ArrangePublication();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha" },
            ReleaseName);
        var handler = CreateHandler(lookup: Lookup(alpha, beta));

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            new CancellationToken(canceled: true));

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await beta.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_EarlierTokenEvictedByLaterBatch_IsStaleWithoutPaidCall()
    {
        // arrange
        Arrange();
        var alpha = Provider("Alpha");
        var beta = Provider("Beta");
        var tinyBinder = new SubtitleCandidateBinder(TimeProvider.System, new Random(31), () => TimeSpan.FromMinutes(5), () => 1);
        var earlier = tinyBinder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha" },
            ReleaseName);
        tinyBinder.IssueRankedBatch(
            new MovieId(MovieIdValue),
            "en",
            [new SubtitleCandidateBindingRequest(Candidate() with { ProviderId = "Beta" }, ReleaseName)]);
        var handler = CreateHandler(candidateBinder: tinyBinder, lookup: Lookup(alpha, beta));

        // act
        var act = () => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), earlier),
            CancellationToken.None);

        // assert
        await Should.ThrowAsync<SubtitleStaleCandidateException>(act);
        await alpha.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
        await beta.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("ambiguous")]
    [InlineData("cancelled")]
    public async Task HandleAsync_FailedAmbiguousOrCancelledUpsert_KeepsPublishedFileAndReturnsFallback(string failureKind)
    {
        // arrange
        Arrange();
        ArrangePublication();
        ArrangeDownload();
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha" },
            ReleaseName);
        Exception failure = failureKind switch
        {
            "ambiguous" => new InvalidOperationException("ambiguous download record write"),
            "cancelled" => new OperationCanceledException(),
            _ => new InvalidOperationException("download record store unavailable"),
        };
        downloadRecords.UpsertAsync(Arg.Any<SubtitleDownloadProvenance>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(failure);
        var recording = new RecordingLogger();
        var handler = CreateHandler(logger: recording);

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        result.Track.Provider.ShouldBeNull();
        result.Track.ReleaseName.ShouldBeNull();
        result.Track.Label.ShouldBe("English");
        result.Track.Language.ShouldBe("en");
        result.Track.Id.ShouldBe(SubtitleTrackToken.For(
            new MovieId(MovieIdValue), "Subs/Heat.1995.1080p-en.srt"));
        await downloadRecords.Received(1).UpsertAsync(
            Arg.Any<SubtitleDownloadProvenance>(), Arg.Any<CancellationToken>());
        await store.Received(1).PublishToSubsAsync(
            Arg.Any<LibraryPath>(),
            PrimaryFileName,
            "en",
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
        var errors = recording.Entries
            .Where(entry => entry.Level == LogLevel.Error)
            .ToList();
        errors.ShouldNotBeEmpty();
        errors[0].Message.ShouldContain(MovieIdValue.ToString());
        errors[0].Message.ShouldContain("Subs/Heat.1995.1080p-en.srt");
    }

    [Fact]
    public async Task HandleAsync_PublicationFailure_WritesNoDownloadRecord()
    {
        // arrange
        Arrange();
        ArrangeDownload();
        var candidateId = IssueCandidate();
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.AttemptsExhausted()));
        var handler = CreateHandler();

        // act
        await Should.ThrowAsync<SubtitleReadOnlyLibraryException>(() => handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None));

        // assert
        await downloadRecords.DidNotReceiveWithAnyArgs().UpsertAsync(
            Arg.Any<SubtitleDownloadProvenance>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_SuccessfulPublication_RecordsEvidenceAndProjectsProviderRelease(bool matchesMovieHash)
    {
        // arrange
        Arrange();
        ArrangePublication();
        ArrangeDownload();
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 34, 56, TimeSpan.Zero));
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha", MatchesMovieHash = matchesMovieHash },
            ReleaseName);
        var handler = CreateHandler(timeProvider: clock);

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await downloadRecords.Received(1).UpsertAsync(
            Arg.Is<SubtitleDownloadProvenance>(download =>
                download.MovieId == new MovieId(MovieIdValue)
                && download.RelativePath == "Subs/Heat.1995.1080p-en.srt"
                && download.ProviderId == "Alpha"
                && download.ReleaseName == ReleaseName
                && download.Language == "en"
                && download.MatchesMovieHash == matchesMovieHash
                && download.MatchPercent == SubtitleMatchScorer.Score("Heat.1995.1080p", ReleaseName, matchesMovieHash)
                && download.DownloadedAtUtc == clock.GetUtcNow()),
            Arg.Any<CancellationToken>());
        result.Track.Provider.ShouldBe("Alpha");
        result.Track.ReleaseName.ShouldBe(ReleaseName);
        result.Track.Label.ShouldBe("English");
        result.Track.Language.ShouldBe("en");
        result.Track.IsDefault.ShouldBeFalse();
        result.Track.Id.ShouldBe(SubtitleTrackToken.For(new MovieId(MovieIdValue), "Subs/Heat.1995.1080p-en.srt"));
    }

    [Fact]
    public async Task HandleAsync_UnknownMatchPercent_StillRecordsDownloadWithNullScore()
    {
        // arrange
        Arrange();
        ArrangePublication();
        ArrangeDownload();
        var candidateId = binder.Issue(
            new MovieId(MovieIdValue),
            "en",
            Candidate() with { ProviderId = "Alpha", ReleaseName = null, MatchesMovieHash = false },
            string.Empty);
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new DownloadSubtitleCommand(new MovieId(MovieIdValue), candidateId),
            CancellationToken.None);

        // assert
        await downloadRecords.Received(1).UpsertAsync(
            Arg.Is<SubtitleDownloadProvenance>(download =>
                download.MatchPercent == null
                && download.ReleaseName == null
                && download.RelativePath == "Subs/Heat.1995.1080p-en.srt"
                && download.ProviderId == "Alpha"),
            Arg.Any<CancellationToken>());
        result.Track.Provider.ShouldBe("Alpha");
        result.Track.ReleaseName.ShouldBeNull();
        result.Track.Label.ShouldBe("English");
    }

    private static Activity StartActivity() => new Activity("test").Start();

    private static List<Activity> CaptureStoppedActivities(string operationName, int movieId)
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
        return stopped;
    }

    private sealed class RecordingLogger : ILogger<DownloadSubtitleCommandHandler>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NoopScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));

        private sealed class NoopScope : IDisposable
        {
            public static readonly NoopScope Instance = new();

            public void Dispose()
            {
            }
        }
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
        reader.EnumerateFiles(Arg.Any<LibraryPath>()).Returns([PrimaryFileName]);
        reader.OpenRead(Arg.Any<LibraryPath>()).Returns(new MemoryStream([0x1A, 0x45, 0xDF, 0xA3]));
    }

    private string IssueCandidate(SubtitleQuota? quota = null) =>
        binder.Issue(new MovieId(MovieIdValue), "en", Candidate(), ReleaseName, quota ?? SubtitleQuota.Unknown);

    private void ArrangeDownload() =>
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));

    private void ArrangePublication() =>
        store.PublishToSubsAsync(
                Arg.Any<LibraryPath>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(SubtitlePublishResult.Published("Heat.1995.1080p-en.srt")));

    private static ISubtitleProvider Provider(string providerId)
    {
        var stub = Substitute.For<ISubtitleProvider>();
        stub.ProviderId.Returns(providerId);
        stub.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidcarPayload, SubtitleQuota.Unknown)));
        return stub;
    }

    private static SubtitleProviderLookup Lookup(
        ISubtitleProvider alpha,
        ISubtitleProvider beta,
        SubtitleProviderConfiguration? alphaConfiguration = null) =>
        new(
            [alpha, beta],
            [
                alphaConfiguration ?? SubtitleProviderConfiguration.Usable(
                    "Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable(
                    "Beta", SubtitleSearchCapabilities.All, TimeSpan.Zero),
            ],
            ["Alpha", "Beta"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

    private DownloadSubtitleCommandHandler CreateHandler(
        SubtitleCandidateBinder? candidateBinder = null,
        bool saveEnabled = true,
        bool providerConfigured = true,
        long maxDownloadBytes = SubtitlesOptions.DefaultMaxSubtitleDownloadBytes,
        int maxAttempts = SubtitlesOptions.DefaultMaxSubtitlePublicationAttempts,
        ILogger<DownloadSubtitleCommandHandler>? logger = null,
        SubtitleLinkHostRefusals? refusals = null,
        TimeProvider? timeProvider = null,
        SubtitleProviderLookup? lookup = null,
        ISubtitleTimingService? timing = null) =>
        new(
            catalog,
            scanner,
            reader,
            store,
            provider,
            candidateBinder ?? binder,
            OptionsFactory.Create(new SubtitlesOptions
            {
                SaveEnabled = saveEnabled,
                PreferredLanguages = ["en"],
                MaxSubtitleDownloadBytes = maxDownloadBytes,
                MaxSubtitlePublicationAttempts = maxAttempts,
            }),
            providerConfigured ? OptionsFactory.Create(ConfiguredProviderOptions()) : UnconfiguredProviderOptions(),
            OptionsFactory.Create(new LibraryOptions
            {
                RootPath = MovieFolder,
                MaxSubtitleCues = 100000,
                MaxSubtitleLineCharacters = 16384,
                MaxSubtitleOutputBytes = 33554432,
            }),
            logger ?? NullLogger<DownloadSubtitleCommandHandler>.Instance,
            refusals ?? new SubtitleLinkHostRefusals(),
            downloadRecords,
            timeProvider ?? TimeProvider.System,
            lookup,
            timing);

    private static Microsoft.Extensions.Options.IOptions<SubtitleProviderOptions> UnconfiguredProviderOptions()
    {
        var options = Substitute.For<Microsoft.Extensions.Options.IOptions<SubtitleProviderOptions>>();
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

    private static SubtitleCandidate Candidate() =>
        new(FileId: 101, Language: "en", DownloadCount: 12, MatchesMovieHash: false, ReleaseName: ReleaseName);

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset current = start;

        public override DateTimeOffset GetUtcNow() => current;

        public void Advance(TimeSpan delta) => current = current.Add(delta);
    }
}
