using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class ListSubtitleTracksQueryHandlerTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly ILibraryFileReader reader = Substitute.For<ILibraryFileReader>();
    private readonly ISubtitleDownloadRecordStore downloadRecords = Substitute.For<ISubtitleDownloadRecordStore>();
    private readonly ListSubtitleTracksQueryHandler handler;

    public ListSubtitleTracksQueryHandlerTests()
    {
        downloadRecords.ReadByMovieAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns([]);
        handler = new ListSubtitleTracksQueryHandler(catalog, scanner, reader, downloadRecords);
    }

    [Fact]
    public async Task HandleAsync_EligibleSidecars_ReauthorizesFolderThenEnumeratesItAndReturnsTokenizedTracks()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        var ct = CancellationToken.None;
        DetailsReturning(id, MovieFolder);
        scanner.ResolvePrimaryVideo(new LibraryPath(MovieFolder))
            .Returns(new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.EnumerateFiles(new LibraryPath(MovieFolder))
            .Returns([PrimaryFileName, $"{Stem}.en.srt", $"{Stem}.default.srt"]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), ct);

        // assert
        result.Tracks.Select(track => track.Label).ShouldBe(["Default", "English"]);
        result.Tracks.Select(track => track.Language).ShouldBe(["und", "en"]);
        result.Tracks.Select(track => track.IsDefault).ShouldBe([true, false]);
        result.Tracks.Select(track => track.Id).ShouldBe(
        [
            SubtitleTrackToken.For(id, $"{Stem}.default.srt"),
            SubtitleTrackToken.For(id, $"{Stem}.en.srt"),
        ]);
        Received.InOrder(() =>
        {
            reader.AuthorizeFolder(new LibraryPath(MovieFolder));
            reader.EnumerateFiles(new LibraryPath(MovieFolder));
        });
    }

    [Fact]
    public async Task HandleAsync_SubsCandidate_ReturnsTokenizedTrackWithRelativeFileName()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        var ct = CancellationToken.None;
        DetailsReturning(id, MovieFolder);
        scanner.ResolvePrimaryVideo(new LibraryPath(MovieFolder))
            .Returns(new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.EnumerateFiles(new LibraryPath(MovieFolder))
            .Returns([PrimaryFileName, $"Subs/{Stem}-eng.srt"]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), ct);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Label.ShouldBe("English");
        track.Language.ShouldBe("en");
        track.Id.ShouldBe(SubtitleTrackToken.For(id, $"Subs/{Stem}-eng.srt"));
    }

    [Fact]
    public async Task HandleAsync_NoEligibleSidecars_ReturnsEmptyTrackList()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id, MovieFolder);
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.EnumerateFiles(Arg.Any<LibraryPath>()).Returns([PrimaryFileName, "Another Movie.srt"]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        result.Tracks.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_MissingMovie_ThrowsNotFoundWithoutTouchingTheLibrary()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        catalog.GetDetailsAsync(id, Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);

        // act
        var act = () => handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
        reader.DidNotReceiveWithAnyArgs().AuthorizeFolder(Arg.Any<LibraryPath>());
        reader.DidNotReceiveWithAnyArgs().EnumerateFiles(Arg.Any<LibraryPath>());
    }

    [Fact]
    public async Task HandleAsync_MissingPrimaryVideo_ThrowsNotFound()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id, MovieFolder);
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Throws(new InvalidTransitionException("no primary video"));

        // act
        var act = () => handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
    }

    [Fact]
    public async Task HandleAsync_DeniedFolder_PropagatesAccessDeniedBeforeEnumeration()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id, MovieFolder);
        reader.When(instance => instance.AuthorizeFolder(Arg.Any<LibraryPath>()))
            .Throw(new LibraryFileAccessDeniedException());

        // act
        var act = () => handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        reader.DidNotReceiveWithAnyArgs().EnumerateFiles(Arg.Any<LibraryPath>());
    }

    [Fact]
    public async Task HandleAsync_MissingMovie_TagsMovieIdAndNotFoundCategory()
    {
        // arrange
        using var activity = new Activity("SubtitleDiagnostics").Start();
        var id = new MovieId(MovieIdValue);
        catalog.GetDetailsAsync(id, Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);

        // act
        var act = () => handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(MovieIdValue);
        activity.GetTagItem(TelemetryConstants.FailureCategoryTagName).ShouldBe(TelemetryConstants.NotFoundOutcome);
    }

    [Fact]
    public async Task HandleAsync_DeniedFolder_TagsMovieIdAndDeniedCategory()
    {
        // arrange
        using var activity = new Activity("SubtitleDiagnostics").Start();
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id, MovieFolder);
        reader.When(instance => instance.AuthorizeFolder(Arg.Any<LibraryPath>()))
            .Throw(new LibraryFileAccessDeniedException());

        // act
        var act = () => handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        activity.GetTagItem(TelemetryConstants.MovieId).ShouldBe(MovieIdValue);
        activity.GetTagItem(TelemetryConstants.FailureCategoryTagName).ShouldBe(TelemetryConstants.DeniedOutcome);
    }

    [Fact]
    public async Task HandleAsync_RecordedSubsSidecar_BatchReadsOnceAndProjectsProvenance()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        var ct = CancellationToken.None;
        ArrangeFiles($"Subs/{Stem}-eng.srt");
        downloadRecords.ReadByMovieAsync(id, ct).Returns([Record($"Subs\\{Stem}-eng.srt", "OpenSubtitles", "release-1", "es")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), ct);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Provider.ShouldBe("OpenSubtitles");
        track.ReleaseName.ShouldBe("release-1");
        track.Label.ShouldBe("English");
        track.Id.ShouldBe(SubtitleTrackToken.For(id, $"Subs/{Stem}-eng.srt"));
        await downloadRecords.Received(1).ReadByMovieAsync(id, ct);
    }

    [Fact]
    public async Task HandleAsync_AdjacentAndSubsPaths_AreJoinedSeparately()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt", $"Subs/{Stem}-eng.srt");
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"Subs/{Stem}-eng.srt", "subs-provider", "subs-release", "en")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var adjacent = result.Tracks.Single(track => track.Id == SubtitleTrackToken.For(id, $"{Stem}.en.srt"));
        var subs = result.Tracks.Single(track => track.Id == SubtitleTrackToken.For(id, $"Subs/{Stem}-eng.srt"));
        adjacent.Provider.ShouldBeNull();
        adjacent.ReleaseName.ShouldBeNull();
        subs.Provider.ShouldBe("subs-provider");
        subs.ReleaseName.ShouldBe("subs-release");
    }

    [Fact]
    public async Task HandleAsync_NoMatchingRecord_KeepsDiscoveryLabelAndNullProvenance()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt");

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Label.ShouldBe("English");
        track.Provider.ShouldBeNull();
        track.ReleaseName.ShouldBeNull();
    }

    [Theory]
    [InlineData("known-provider", null)]
    [InlineData(null, "known-release")]
    public async Task HandleAsync_PartiallyKnownProvenance_ProjectsEachFieldIndependently(string? provider, string? release)
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt");
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"{Stem}.en.srt", provider ?? string.Empty, release ?? string.Empty, "en")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Provider.ShouldBe(provider);
        track.ReleaseName.ShouldBe(release);
        track.Label.ShouldBe("English");
    }

    [Fact]
    public async Task HandleAsync_RowWithoutFile_ExcludesTrack()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles();
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"{Stem}.en.srt", "provider", "release", "en")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        result.Tracks.ShouldBeEmpty();
    }

    [Fact]
    public async Task HandleAsync_StoredLanguageConflicts_DiscoveryLanguageStaysAuthoritative()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt");
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"{Stem}.en.srt", "provider", "release", "es")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Language.ShouldBe("en");
        track.Label.ShouldBe("English");
        track.Provider.ShouldBe("provider");
        track.ReleaseName.ShouldBe("release");
    }

    [Fact]
    public async Task HandleAsync_ReplacementRowNotCommitted_ListsPriorProvenance()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt");
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"{Stem}.en.srt", "old-provider", "old-release", "en")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Provider.ShouldBe("old-provider");
        track.ReleaseName.ShouldBe("old-release");
    }

    [Fact]
    public async Task HandleAsync_ReplacementRowCommitted_ListsNewProvenance()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles($"{Stem}.en.srt");
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>())
            .Returns([Record($"{Stem}.en.srt", "new-provider", "new-release", "en")]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        var track = result.Tracks.ShouldHaveSingleItem();
        track.Provider.ShouldBe("new-provider");
        track.ReleaseName.ShouldBe("new-release");
    }

    [Fact]
    public async Task HandleAsync_MixedLanguages_RanksInsideEachDiscoveryLanguagePartition()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        ArrangeFiles(
            $"{Stem}.en.srt",
            $"{Stem}.es.srt",
            $"{Stem}.en(1).srt",
            $"{Stem}.fr.srt");
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        downloadRecords.ReadByMovieAsync(id, Arg.Any<CancellationToken>()).Returns(
        [
            Provenance($"{Stem}.en.srt", "p", "r", "en", hash: false, score: 50, start.AddDays(1)),
            Provenance($"{Stem}.es.srt", "p", "r", "es", hash: true, score: 90, start.AddDays(2)),
            Provenance($"{Stem}.en(1).srt", "p", "r", "en", hash: true, score: 100, start.AddDays(3)),
        ]);

        // act
        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(id), CancellationToken.None);

        // assert
        result.Tracks.Select(track => track.Language).ShouldBe(["en", "en", "es", "fr"]);
        result.Tracks.Select(track => track.Id).ShouldBe(
        [
            SubtitleTrackToken.For(id, $"{Stem}.en(1).srt"),
            SubtitleTrackToken.For(id, $"{Stem}.en.srt"),
            SubtitleTrackToken.For(id, $"{Stem}.es.srt"),
            SubtitleTrackToken.For(id, $"{Stem}.fr.srt"),
        ]);
    }

    private static string Stem => "Heat.1995.1080p";

    private void ArrangeFiles(params string[] sidecars)
    {
        DetailsReturning(new MovieId(MovieIdValue), MovieFolder);
        scanner.ResolvePrimaryVideo(new LibraryPath(MovieFolder))
            .Returns(new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
        reader.EnumerateFiles(new LibraryPath(MovieFolder))
            .Returns([PrimaryFileName, .. sidecars]);
    }

    private static SubtitleDownloadProvenance Record(
        string relativePath,
        string provider,
        string? release,
        string language) =>
        Provenance(relativePath, provider, release, language, hash: true, score: 90, DateTimeOffset.UnixEpoch);

    private static SubtitleDownloadProvenance Provenance(
        string relativePath,
        string provider,
        string? release,
        string language,
        bool hash,
        int? score,
        DateTimeOffset downloadedAt) =>
        new(
            new MovieId(MovieIdValue),
            SubtitleDownloadPath.Canonicalize(relativePath),
            provider,
            release,
            language,
            hash,
            score,
            downloadedAt);

    private void DetailsReturning(MovieId id, string storedPath) =>
        catalog.GetDetailsAsync(id, Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            id,
            "Heat",
            new LibraryPath(storedPath),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));
}
