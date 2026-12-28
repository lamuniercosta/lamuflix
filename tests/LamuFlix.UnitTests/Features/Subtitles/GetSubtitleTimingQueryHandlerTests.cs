using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class GetSubtitleTimingQueryHandlerTests
{
    private const int MovieIdValue = 42;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string Stem = "Heat.1995.1080p";
    private const string FullVideoPath = @"C:\library\Heat (1995)\Heat.1995.1080p.mkv";
    private const string FullSubtitlePath = @"C:\library\Heat (1995)\Heat.1995.1080p.en.srt";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly ILibraryFileReader reader = Substitute.For<ILibraryFileReader>();
    private readonly ISubtitleTimingService timing = Substitute.For<ISubtitleTimingService>();

    [Fact]
    public async Task HandleAsync_EligibleTrack_ReturnsTimingStateForResolvedPaths()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id);
        PrimaryReturning();
        reader.EnumerateFiles(new LibraryPath(MovieFolder)).Returns([PrimaryFileName, $"{Stem}.en.srt"]);
        reader.ResolveFilePath(new LibraryPath($"{MovieFolder}/{PrimaryFileName}")).Returns(FullVideoPath);
        reader.ResolveFilePath(new LibraryPath($"{MovieFolder}/{Stem}.en.srt")).Returns(FullSubtitlePath);
        timing.GetOrStart(Arg.Any<string>(), Arg.Any<string>())
            .Returns(new SubtitleTimingState(SubtitleTimingStatus.Measured, -8200));
        var handler = CreateHandler();

        // act
        var result = await handler.HandleAsync(
            new GetSubtitleTimingQuery(id, SubtitleTrackToken.For(id, $"{Stem}.en.srt")),
            CancellationToken.None);

        // assert
        result.State.Status.ShouldBe(SubtitleTimingStatus.Measured);
        result.State.DelayMs.ShouldBe(-8200);
        timing.Received(1).GetOrStart(FullVideoPath, FullSubtitlePath);
    }

    [Fact]
    public async Task HandleAsync_UnknownTrack_ThrowsNotFoundWithoutStartingMeasurement()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        DetailsReturning(id);
        PrimaryReturning();
        reader.EnumerateFiles(Arg.Any<LibraryPath>()).Returns([PrimaryFileName, $"{Stem}.en.srt"]);
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new GetSubtitleTimingQuery(id, "tampered-token"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
        timing.DidNotReceiveWithAnyArgs().GetOrStart(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task HandleAsync_MissingMovie_ThrowsNotFoundWithoutStartingMeasurement()
    {
        // arrange
        var id = new MovieId(MovieIdValue);
        catalog.GetDetailsAsync(id, Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        var handler = CreateHandler();

        // act
        var act = () => handler.HandleAsync(new GetSubtitleTimingQuery(id, "any"), CancellationToken.None);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
        timing.DidNotReceiveWithAnyArgs().GetOrStart(Arg.Any<string>(), Arg.Any<string>());
    }

    private GetSubtitleTimingQueryHandler CreateHandler() => new(catalog, scanner, reader, timing);

    private void DetailsReturning(MovieId id) =>
        catalog.GetDetailsAsync(id, Arg.Any<CancellationToken>()).Returns(new MovieDetails(
            id,
            "Heat",
            new LibraryPath(MovieFolder),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched));

    private void PrimaryReturning() =>
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(
            new PrimaryVideo(new LibraryPath($"{MovieFolder}/{PrimaryFileName}"), new MediaFormat("mkv")));
}
