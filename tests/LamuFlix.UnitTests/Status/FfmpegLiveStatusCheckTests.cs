using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Status;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Thumbnails;
using NSubstitute;

namespace LamuFlix.UnitTests.Status;

public sealed class FfmpegLiveStatusCheckTests
{
    private const string Path = "X:/tools/ffmpeg.exe";
    private const string Sentinel = "SENTINEL-DO-NOT-EMIT";

    [Fact]
    public async Task Disabled_ReportsOffAndStartsNoProcess()
    {
        // arrange
        var runner = Substitute.For<IProcessRunner>();
        var check = Check(false, FileSystem(), runner);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Off);
        result.Kind.ShouldBe(StatusKind.Live);
        result.Summary.ShouldContain("no process was started");
        await runner.DidNotReceive().RunAsync(
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<string>>(),
            Arg.Any<TimeSpan>(),
            Arg.Any<CancellationToken>(),
            Arg.Any<string?>());
    }

    [Fact]
    public async Task MissingExecutable_ReportsFailingAndStartsNoProcess()
    {
        // arrange
        var runner = Substitute.For<IProcessRunner>();
        var check = Check(true, new MockFileSystem(), runner);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Failing);
        result.Summary.ShouldContain(Path);
        await runner.DidNotReceive().RunAsync(
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<string>>(),
            Arg.Any<TimeSpan>(),
            Arg.Any<CancellationToken>(),
            Arg.Any<string?>());
    }

    [Fact]
    public async Task AvailableExecutable_UsesFixedArgumentAndReportsOnlyFirstOutputLine()
    {
        // arrange
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync(Path, Arg.Any<IReadOnlyList<string>>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ProcessResult(
                true,
                0,
                $"ffmpeg version 8.0{Environment.NewLine}{Sentinel}",
                string.Empty,
                null)));
        var check = Check(true, FileSystem(), runner);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Ok);
        result.Summary.ShouldContain("ffmpeg version 8.0");
        result.Summary.ShouldNotContain(Sentinel);
        await runner.Received(1).RunAsync(
            Path,
            Arg.Is<IReadOnlyList<string>>(arguments => arguments.Count == 1 && arguments[0] == "-version"),
            TimeSpan.FromSeconds(5),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("TimedOut", "timed out after 5 seconds")]
    [InlineData("LaunchFailed", "did not complete")]
    public async Task FailedProbe_ReportsFixedSummary(string failureReason, string expectedText)
    {
        // arrange
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync(Path, Arg.Any<IReadOnlyList<string>>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ProcessResult(false, null, string.Empty, Sentinel, failureReason)));
        var check = Check(true, FileSystem(), runner);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Failing);
        result.Summary.ShouldContain(expectedText);
        result.Summary.ShouldNotContain(Sentinel);
    }

    private static FfmpegLiveStatusCheck Check(bool enabled, IFileSystem fileSystem, IProcessRunner runner) =>
        new(
            Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions
            {
                Enabled = enabled,
                FfmpegPath = Path,
            }),
            fileSystem,
            runner);

    private static MockFileSystem FileSystem()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile(Path, new MockFileData("ffmpeg"));
        return fileSystem;
    }
}
