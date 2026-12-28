// ReSharper disable NullableWarningSuppressionIsUsed
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Trait("Category", "RequiresFfmpeg")]
public sealed class Mp4KeyframeReaderIntegrationTests
{
    [Fact]
    public async Task TryRead_H264WithBFrames_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "h264b.mp4",
            VideoArgs("-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p"));
    }

    [Fact]
    public async Task TryRead_H264WithoutBFrames_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "h264nb.mp4",
            VideoArgs("-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "0", "-pix_fmt", "yuv420p"));
    }

    [Fact]
    public async Task TryRead_H265OpenGop_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "h265og.mp4",
            VideoArgs(
                "-c:v", "libx265", "-preset", "ultrafast", "-g", "60", "-pix_fmt", "yuv420p",
                "-tag:v", "hvc1", "-x265-params", "open-gop=1"));
    }

    [Fact]
    public async Task TryRead_MoovAtFront_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "faststart.mp4",
            VideoArgs(
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p",
                "-movflags", "+faststart"));
    }

    [Fact]
    public async Task TryRead_VariableFrameRate_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "vfr.mp4",
            VideoArgs(
                "-vf", "setpts='if(lt(N,90),N/(30*TB),3+(N-90)/(6*TB))'", "-vsync", "vfr",
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "30", "-bf", "2", "-pix_fmt", "yuv420p"));
    }

    [Fact]
    public async Task TryRead_CutWithCopyEditList_EqualsFfprobeScan()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var source = Path.Combine(dir, "base.mp4");
            var cut = Path.Combine(dir, "cut.mp4");
            await RunAsync(runner, "ffmpeg", [.. VideoArgs(
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p"), source]);
            await RunAsync(runner, "ffmpeg", ["-ss", "2.5", "-i", source, "-c", "copy", cut]);
            await CompareAsync(runner, cut);
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    [Fact]
    public async Task TryRead_Ac3Sound_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "ac3.mp4",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30:duration=6",
                "-f", "lavfi", "-i", "sine=frequency=440:duration=6",
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p",
                "-c:a", "ac3",
            ]);
    }

    [Fact]
    public async Task TryRead_AudioStartsLater_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync(
            "auddelay.mp4",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30:duration=6",
                "-itsoffset", "1.5",
                "-f", "lavfi", "-i", "sine=frequency=880:duration=6",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p",
                "-c:a", "ac3",
            ]);
    }

    [Fact]
    public async Task TryRead_Mpeg4Part2_EqualsFfprobeScan()
    {
        await CompareGeneratedAsync("mpeg4.mp4", VideoArgs("-c:v", "mpeg4", "-g", "60", "-bf", "2"));
    }

    [Fact]
    public async Task TryRead_SubtitleEndsBeforeVideo_EqualsFfprobeScan()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = await GenerateWithSubtitlesAsync(runner, dir, "00:00:04,000");
            await CompareAsync(runner, path);
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    [Fact]
    public async Task TryRead_SubtitleEndsHalfSecondAfterVideo_ReturnsUnusable()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = await GenerateWithSubtitlesAsync(runner, dir, "00:00:06,500");
            await ExpectUnusableAsync(runner, path);
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    [Fact]
    public async Task TryRead_SubtitleEndsFiveSecondsAfterVideo_ReturnsUnusable()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = await GenerateWithSubtitlesAsync(runner, dir, "00:00:11,000");
            await ExpectUnusableAsync(runner, path);
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    [Fact]
    public async Task TryRead_TimecodeTrack_EqualsScanOrReturnsUnusable()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = Path.Combine(dir, "tmcd.mp4");
            await RunAsync(runner, "ffmpeg", [.. VideoArgs(
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "0", "-pix_fmt", "yuv420p",
                "-timecode", "01:00:00:00"), path]);
            var readerResult = ReadWithReader(path);
            if (readerResult.Status == Mp4ReadStatus.Ok)
            {
                var scan = await ScanAsync(runner, path);
                readerResult.Index!.Keyframes.ShouldBe(scan!.Keyframes, tolerance: 0.000001);
                readerResult.Index.Duration.ShouldBe(scan.Duration, tolerance: 0.000001);
            }
            else
            {
                readerResult.Status.ShouldBe(Mp4ReadStatus.Unusable, readerResult.Reason);
            }
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    private static async Task<string> GenerateWithSubtitlesAsync(SystemProcessRunner runner, string dir, string secondCueEnd)
    {
        var srtPath = Path.Combine(dir, "subs.srt");
        await File.WriteAllTextAsync(
            srtPath,
            $"1\r\n00:00:00,000 --> 00:00:02,000\r\nHello\r\n\r\n2\r\n00:00:02,000 --> {secondCueEnd}\r\nLonger\r\n",
            TestContext.Current.CancellationToken);
        var path = Path.Combine(dir, "subtitled.mp4");
        await RunAsync(runner, "ffmpeg",
        [
            "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30:duration=6",
            "-f", "lavfi", "-i", "sine=frequency=440:duration=6",
            "-i", srtPath,
            "-map", "0:v", "-map", "1:a", "-map", "2:s",
            "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "0", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-c:s", "mov_text",
            path,
        ]);
        return path;
    }

    private static async Task ExpectUnusableAsync(SystemProcessRunner runner, string path)
    {
        var readerResult = ReadWithReader(path);
        readerResult.Status.ShouldBe(Mp4ReadStatus.Unusable, readerResult.Reason);
        var scan = await ScanAsync(runner, path);
        scan!.Keyframes.Count.ShouldBeGreaterThan(0);
    }

    private static async Task CompareGeneratedAsync(string fileName, IReadOnlyList<string> videoArguments)
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = Path.Combine(dir, fileName);
            await RunAsync(runner, "ffmpeg", [.. videoArguments, path]);
            await CompareAsync(runner, path);
        }
        finally
        {
            DeleteDir(dir);
        }
    }

    private static async Task CompareAsync(SystemProcessRunner runner, string path)
    {
        var readerResult = ReadWithReader(path);
        readerResult.Status.ShouldBe(Mp4ReadStatus.Ok, readerResult.Reason);
        var scan = await ScanAsync(runner, path);
        readerResult.Index!.Keyframes.ShouldBe(scan!.Keyframes, tolerance: 0.000001);
        readerResult.Index.Duration.ShouldBe(scan.Duration, tolerance: 0.000001);
        readerResult.Index.Keyframes.Count.ShouldBeGreaterThan(0);
    }

    private static Mp4ReadResult ReadWithReader(string path)
    {
        using var source = new EbmlBufferedSource(new EbmlFileSource(path));
        return Mp4KeyframeReader.TryRead(source);
    }

    private static async Task<KeyframeIndex?> ScanAsync(SystemProcessRunner runner, string path)
    {
        var result = await runner.RunAsync(
            "ffprobe",
            [
                "-v", "error", "-select_streams", "v:0", "-skip_frame", "nokey",
                "-show_entries", "frame=best_effort_timestamp_time:format=duration",
                "-of", "json", path,
            ],
            TimeSpan.FromSeconds(60),
            TestContext.Current.CancellationToken);
        result.Success.ShouldBeTrue(result.FailureReason ?? result.StandardError);
        KeyframeScanParser.TryParse(result.StandardOutput, out var index).ShouldBeTrue();
        return index;
    }

    private static async Task RunAsync(
        SystemProcessRunner runner, string tool, IReadOnlyList<string> arguments)
    {
        var result = await runner.RunAsync(
            tool,
            ["-v", "error", "-y", .. arguments],
            TimeSpan.FromSeconds(120),
            TestContext.Current.CancellationToken);
        result.Success.ShouldBeTrue($"{tool} failed: {result.FailureReason} {result.StandardError}");
    }

    private static List<string> VideoArgs(params string[] codecArguments) =>
        ["-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30:duration=6", .. codecArguments];

    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lamuflix-mp4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public async Task TryRead_Fragmented_ReturnsUnusableAndScanStillWorks()
    {
        var dir = NewTempDir();
        try
        {
            var runner = new SystemProcessRunner();
            await Dev575Ac13Support.EnsureToolsAvailableAsync();
            var path = Path.Combine(dir, "frag.mp4");
            await RunAsync(runner, "ffmpeg", [.. VideoArgs(
                "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-bf", "3", "-pix_fmt", "yuv420p",
                "-f", "mp4", "-movflags", "+frag_keyframe+empty_moov"), path]);
            var readerResult = ReadWithReader(path);
            readerResult.Status.ShouldBe(Mp4ReadStatus.Unusable, readerResult.Reason);
            var scan = await ScanAsync(runner, path);
            scan!.Keyframes.Count.ShouldBeGreaterThan(0);
        }
        finally
        {
            DeleteDir(dir);
        }
    }
}
