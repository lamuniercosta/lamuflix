using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class MatroskaCuesReaderTests
{
    private const double ToleranceSeconds = 0.0011;

    [Fact]
    public async Task TryRead_H264WithBFramesAndAc3_MatchesFfprobeScan()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var path = await MakeAsync(
            temporary.Path,
            "h264.mkv",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=12",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=12",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-bf", "3", "-g", "25",
                "-c:a", "ac3", "-shortest",
            ]);

        // act
        var cues = ReadCues(path);
        var scan = await ScanAsync(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.Ok, cues.Reason);
        AssertMatchesScan("h264", cues.Index.ShouldNotBeNull(), scan);
    }

    [Fact]
    public async Task TryRead_H265WithAc3_MatchesFfprobeScan()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var path = await MakeAsync(
            temporary.Path,
            "h265.mkv",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=12",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=12",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx265", "-preset", "ultrafast", "-bf", "3", "-g", "25",
                "-c:a", "ac3", "-shortest",
            ]);

        // act
        var cues = ReadCues(path);
        var scan = await ScanAsync(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.Ok, cues.Reason);
        AssertMatchesScan("h265", cues.Index.ShouldNotBeNull(), scan);
    }

    [Fact]
    public async Task TryRead_CuesToFront_MatchesFfprobeScan()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var path = await MakeAsync(
            temporary.Path,
            "cues-front.mkv",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=12",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=12",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-bf", "3", "-g", "25",
                "-c:a", "ac3", "-shortest", "-cues_to_front", "1",
            ]);

        // act
        var cues = ReadCues(path);
        var scan = await ScanAsync(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.Ok, cues.Reason);
        AssertMatchesScan("cues-to-front", cues.Index.ShouldNotBeNull(), scan);
    }

    [Fact]
    public async Task TryRead_CutWithStreamCopy_MatchesFfprobeScan()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var basePath = await MakeAsync(
            temporary.Path,
            "base.mkv",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=12",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=12",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-bf", "3", "-g", "25",
                "-c:a", "ac3", "-shortest",
            ]);
        var path = await MakeAsync(temporary.Path, "cut.mkv", ["-ss", "3", "-i", basePath, "-c", "copy"]);

        // act
        var cues = ReadCues(path);
        var scan = await ScanAsync(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.Ok, cues.Reason);
        AssertMatchesScan("cut-copy", cues.Index.ShouldNotBeNull(), scan);
    }

    [Fact]
    public async Task TryRead_VideoStartsLaterThanSound_MatchesFfprobeScan()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var path = await MakeAsync(
            temporary.Path,
            "late-video.mkv",
            [
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=13",
                "-itsoffset", "0.5",
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=12",
                "-map", "1:v", "-map", "0:a",
                "-c:v", "libx264", "-preset", "ultrafast", "-bf", "3", "-g", "25",
                "-c:a", "ac3", "-shortest",
            ]);

        // act
        var cues = ReadCues(path);
        var scan = await ScanAsync(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.Ok, cues.Reason);
        AssertMatchesScan("late-video", cues.Index.ShouldNotBeNull(), scan);
    }

    [Fact]
    public async Task TryRead_KeyframeGapOverTwentySeconds_IsRejected()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        using var temporary = new TemporaryHlsScratch();
        var path = await MakeAsync(
            temporary.Path,
            "long-gap.mkv",
            [
                "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=10:duration=35",
                "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=35",
                "-map", "0:v", "-map", "1:a",
                "-c:v", "libx264", "-preset", "ultrafast",
                "-g", "300", "-keyint_min", "300", "-sc_threshold", "0",
                "-c:a", "ac3", "-shortest",
            ]);

        // act
        var cues = ReadCues(path);

        // assert
        cues.Status.ShouldBe(CuesReadStatus.UnusableBounds, cues.Reason);
        cues.Index.ShouldBeNull();
    }

    private static CuesReadResult ReadCues(string path)
    {
        using var source = new EbmlFileSource(path);
        return MatroskaCuesReader.TryRead(source);
    }

    private static async Task<string> MakeAsync(string directory, string fileName, string[] arguments)
    {
        var path = System.IO.Path.Combine(directory, fileName);
        var runner = new SystemProcessRunner();
        var result = await runner.RunAsync(
            "ffmpeg",
            ["-y", .. arguments, path],
            TimeSpan.FromSeconds(180));
        result.Success.ShouldBeTrue(
            $"ffmpeg failed for {fileName}: {result.FailureReason}. {result.StandardError}");
        return path;
    }

    private static async Task<KeyframeIndex> ScanAsync(string path)
    {
        var runner = new SystemProcessRunner();
        var result = await runner.RunAsync(
            "ffprobe",
            [
                "-v", "error",
                "-select_streams", "v:0",
                "-skip_frame", "nokey",
                "-show_entries", "frame=best_effort_timestamp_time:format=duration",
                "-of", "json",
                path,
            ],
            TimeSpan.FromSeconds(180));
        result.Success.ShouldBeTrue($"ffprobe scan failed: {result.FailureReason}. {result.StandardError}");
        var parsed = KeyframeScanParser.TryParse(result.StandardOutput, out var index);
        parsed.ShouldBeTrue("ffprobe scan output did not parse.");
        return index.ShouldNotBeNull();
    }

    private static void AssertMatchesScan(string caseName, KeyframeIndex cues, KeyframeIndex scan)
    {
        var extras = cues.Keyframes
            .Where(cue => scan.Keyframes.All(frame => Math.Abs(frame - cue) > ToleranceSeconds))
            .ToList();
        var missing = scan.Keyframes
            .Where(frame => cues.Keyframes.All(cue => Math.Abs(frame - cue) > ToleranceSeconds))
            .ToList();
        extras.Count.ShouldBe(
            0,
            $"{caseName}: {extras.Count} cue time(s) are not keyframes found by the scan " +
            $"(cues={cues.Keyframes.Count}, scan={scan.Keyframes.Count}, " +
            $"extras=[{Join(extras)}], missing=[{Join(missing)}]).");
        missing.Count.ShouldBe(
            0,
            $"{caseName}: index misses {missing.Count} scan keyframe(s) " +
            $"(cues={cues.Keyframes.Count}, scan={scan.Keyframes.Count}, missing=[{Join(missing)}]).");
    }

    private static string Join(List<double> values) =>
        string.Join(", ", values.Take(10).Select(value => value.ToString("0.###", CultureInfo.InvariantCulture)));
}
