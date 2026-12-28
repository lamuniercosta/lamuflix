using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;

namespace LamuFlix.UnitTests.Streaming;

public sealed class SubtitleTimingSamplerTests
{
    [Fact]
    public void ProbeArguments_RequestsDurationAndStreamDetails()
    {
        // arrange
        const string video = "movie.mkv";

        // act
        var arguments = SubtitleTimingSampler.ProbeArguments(video);

        // assert
        arguments.ShouldContain("-show_entries");
        arguments.ShouldContain("format=duration:stream=index,codec_type,codec_name,channel_layout:stream_disposition=forced");
        arguments[^1].ShouldBe(video);
    }

    [Fact]
    public void SoundArguments_FrontCentreLayout_UsesPanFilterChain()
    {
        // arrange
        const string video = "movie.mkv";

        // act
        var arguments = SubtitleTimingSampler.SoundArguments(video, "5.1", 600);

        // assert
        arguments.ShouldContain("0:a:0");
        arguments.ShouldContain(
            "pan=mono|c0=FC,highpass=f=200,lowpass=f=3500,aresample=8000,asetnsamples=n=800:p=0,astats=metadata=1:reset=1,ametadata=mode=print:key=lavfi.astats.Overall.RMS_level:file=-");
    }

    [Fact]
    public void SoundArguments_StereoLayout_UsesMonoAformat()
    {
        // arrange
        const string video = "movie.mkv";

        // act
        var arguments = SubtitleTimingSampler.SoundArguments(video, "stereo", 600);

        // assert
        arguments.ShouldContain(arg => arg.StartsWith("aformat=channel_layouts=mono,highpass", StringComparison.Ordinal));
    }

    [Fact]
    public void BuiltInArguments_MapsTheStreamToSrt()
    {
        // arrange
        const string video = "movie.mkv";

        // act
        var arguments = SubtitleTimingSampler.BuiltInArguments(video, 3, 600);

        // assert
        arguments.ShouldContain("0:3");
        arguments.ShouldContain("srt");
        arguments.ShouldContain("600");
        arguments.ShouldContain("840");
        arguments.ShouldContain("-copyts");
        arguments.ShouldContain("-start_at_zero");
        arguments.ShouldContain("-to");
        arguments.ShouldNotContain("-t");
    }

    [Fact]
    public void ReferenceFromCues_CueStraddlingWindowStart_MarksFromStepZero()
    {
        // arrange
        var cues = new[] { new SubtitleCueInterval(599_000, 601_000) };

        // act
        var reference = SubtitleTimingSampler.ReferenceFromCues(cues, 600);

        // assert
        reference[0].ShouldBe(1d);
        reference[9].ShouldBe(1d);
        reference[10].ShouldBe(0d);
    }

    [Fact]
    public void ReferenceFromCues_CueFullyBeforeWindow_MarksNothing()
    {
        // arrange
        var cues = new[] { new SubtitleCueInterval(500_000, 501_500) };

        // act
        var reference = SubtitleTimingSampler.ReferenceFromCues(cues, 600);

        // assert
        reference.ShouldAllBe(value => value == 0);
    }

    [Fact]
    public async Task MeasureAsync_ForcedFirstTextTrack_SkipsItAndUsesNextTextTrack()
    {
        // arrange
        var runner = FakeProcessRunner.Responding((executable, arguments) =>
            FakeResponses.IsProbe(executable, arguments)
                ? ProcessResultFor(FakeResponses.ProbeJsonForcedFirst())
                : ProcessResultFor(SubtitleTimingFakeData.SrtForWindow(FakeResponses.StartOf(arguments))));
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));

        // act
        var outcome = await sampler.MeasureAsync(files.VideoPath, files.SubtitlePath, CancellationToken.None);

        // assert
        outcome.Clear.ShouldBeTrue();
        outcome.Kind.ShouldBe("BuiltInSubtitle");
        outcome.DelayMs.ShouldBe(-10000);
        runner.Calls.ShouldContain(call => FakeResponses.HasArg(call.Arguments, "0:3"));
        runner.Calls.ShouldNotContain(call => FakeResponses.HasArg(call.Arguments, "0:2"));
    }

    [Fact]
    public void ParseRmsLevels_ParsesLevelsAndInfinityThenPads()
    {
        // arrange
        const string output = "lavfi.astats.Overall.RMS_level=-30.5\njunk line\nlavfi.astats.Overall.RMS_level=-inf\n";

        // act
        var levels = SubtitleTimingSampler.ParseRmsLevels(output);

        // assert
        levels.Length.ShouldBe(2400);
        levels[0].ShouldBe(-30.5);
        levels[1].ShouldBe(-90);
        levels[2].ShouldBe(-90);
    }

    [Fact]
    public async Task MeasureAsync_ShortFilm_ReturnsUnclearAfterProbeOnly()
    {
        // arrange
        var runner = FakeProcessRunner.Responding((_, _) =>
            ProcessResultFor(FakeResponses.ProbeJson(600, "5.1", withText: false)));
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));

        // act
        var outcome = await sampler.MeasureAsync(files.VideoPath, files.SubtitlePath, CancellationToken.None);

        // assert
        outcome.Clear.ShouldBeFalse();
        runner.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task MeasureAsync_ProbeFails_ThrowsInsteadOfReturningUnclear()
    {
        // arrange
        var runner = FakeProcessRunner.Responding((_, _) => new ProcessResult(false, 1, string.Empty, "boom", "NonZeroExit"));
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var videoPath = files.VideoPath;
        var subtitlePath = files.SubtitlePath;

        // act
        var act = async () => await sampler.MeasureAsync(videoPath, subtitlePath, CancellationToken.None);

        // assert
        await act.ShouldThrowAsync<InvalidOperationException>();
        runner.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task MeasureAsync_ProbeOutputUnreadable_ThrowsInsteadOfReturningUnclear()
    {
        // arrange
        var runner = FakeProcessRunner.Responding((_, _) => ProcessResultFor("not json"));
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var videoPath = files.VideoPath;
        var subtitlePath = files.SubtitlePath;

        // act
        var act = async () => await sampler.MeasureAsync(videoPath, subtitlePath, CancellationToken.None);

        // assert
        await act.ShouldThrowAsync<InvalidOperationException>();
        runner.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task MeasureAsync_ClearBuiltInTrack_UsesItWithoutSound()
    {
        // arrange
        var runner = FakeProcessRunner.Responding(FakeResponses.RespondBuiltInClear);
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));

        // act
        var outcome = await sampler.MeasureAsync(files.VideoPath, files.SubtitlePath, CancellationToken.None);

        // assert
        outcome.Clear.ShouldBeTrue();
        outcome.Kind.ShouldBe("BuiltInSubtitle");
        outcome.DelayMs.ShouldBe(-10000);
        runner.CallCount.ShouldBe(6);
    }

    [Fact]
    public async Task MeasureAsync_UnclearBuiltInTrack_FallsBackToSound()
    {
        // arrange
        var runner = FakeProcessRunner.Responding(FakeResponses.RespondSoundClear);
        var sampler = new SubtitleTimingSampler(runner, "ffmpeg");
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));

        // act
        var outcome = await sampler.MeasureAsync(files.VideoPath, files.SubtitlePath, CancellationToken.None);

        // assert
        outcome.Clear.ShouldBeTrue();
        outcome.Kind.ShouldBe("Sound");
        outcome.DelayMs.ShouldBe(-10000);
    }

    private static ProcessResult ProcessResultFor(string stdout) => new(true, 0, stdout, string.Empty, null);

    private sealed class TimingFiles : IDisposable
    {
        public TimingFiles(string subtitleText)
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-timing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            VideoPath = Path.Combine(Root, "movie.mkv");
            SubtitlePath = Path.Combine(Root, "movie.srt");
            File.WriteAllBytes(VideoPath, [1, 2, 3]);
            File.WriteAllText(SubtitlePath, subtitleText);
        }

        private string Root { get; }

        public string VideoPath { get; }

        public string SubtitlePath { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}

internal sealed class FakeProcessRunner(
    Func<string, IReadOnlyList<string>, CancellationToken, Task<ProcessResult>> responder) : IProcessRunner
{
    private readonly List<(string Executable, IReadOnlyList<string> Arguments)> calls = [];

    public static FakeProcessRunner Responding(
        Func<string, IReadOnlyList<string>, ProcessResult> responder) =>
        new((executable, arguments, _) => Task.FromResult(responder(executable, arguments)));

    public static FakeProcessRunner RespondingAsync(
        Func<string, IReadOnlyList<string>, CancellationToken, Task<ProcessResult>> responder) =>
        new(responder);

    public int CallCount
    {
        get
        {
            lock (calls)
            {
                return calls.Count;
            }
        }
    }

    public IReadOnlyList<(string Executable, IReadOnlyList<string> Arguments)> Calls
    {
        get
        {
            lock (calls)
            {
                return [.. calls];
            }
        }
    }

    public async Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        string? workingDirectory = null)
    {
        lock (calls)
        {
            calls.Add((executable, arguments));
        }

        return await responder(executable, arguments, cancellationToken).ConfigureAwait(false);
    }
}

internal static class SubtitleTimingFakeData
{
    private static List<SubtitleCueInterval> Speech()
    {
        var random = new Random(42);
        var cues = new List<SubtitleCueInterval>();
        var at = 5.0;
        while (at < 3550)
        {
            var duration = 1.5 + (random.NextDouble() * 3.0);
            cues.Add(new SubtitleCueInterval(ToMs(at), ToMs(at + duration)));
            at += duration + 1.0 + (random.NextDouble() * 4.0);
        }

        return cues;
    }

    public static string ShiftedSubtitleText(double shiftSeconds)
    {
        var builder = new StringBuilder();
        var number = 1;
        foreach (var cue in Speech())
        {
            var shiftMs = (long)Math.Round(shiftSeconds * 1000.0);
            AppendCue(builder, number, cue.StartMs + shiftMs, cue.EndMs + shiftMs);
            number++;
        }

        return builder.ToString();
    }

    public static string SrtForWindow(double startSeconds)
    {
        var builder = new StringBuilder();
        var number = 1;
        var windowStartMs = ToMs(startSeconds);
        foreach (var cue in Speech())
        {
            if (AppendRelativeCue(builder, number, cue, windowStartMs))
            {
                number++;
            }
        }

        return builder.ToString();
    }

    public static string RmsForWindow(double startSeconds)
    {
        var builder = new StringBuilder();
        var windowStartMs = ToMs(startSeconds);
        for (var step = 0; step < 2400; step++)
        {
            var atMs = windowStartMs + (step * 100L);
            builder.Append(SpeechAt(atMs) ? "lavfi.astats.Overall.RMS_level=-25\n" : "lavfi.astats.Overall.RMS_level=-inf\n");
        }

        return builder.ToString();
    }

    private static bool SpeechAt(long atMs)
    {
        foreach (var cue in Speech())
        {
            if (atMs >= cue.StartMs && atMs < cue.EndMs)
            {
                return true;
            }
        }

        return false;
    }

    private static bool AppendRelativeCue(
        StringBuilder builder,
        int number,
        SubtitleCueInterval cue,
        long windowStartMs)
    {
        if (cue.EndMs <= windowStartMs || cue.StartMs >= windowStartMs + 240_000)
        {
            return false;
        }

        AppendCue(builder, number, cue.StartMs, cue.EndMs);
        return true;
    }

    private static void AppendCue(StringBuilder builder, int number, long startMs, long endMs)
    {
        builder.Append(number).Append('\n');
        builder.Append(FormatTimestamp(startMs)).Append(" --> ").Append(FormatTimestamp(endMs)).Append('\n');
        builder.Append("line\n\n");
    }

    private static string FormatTimestamp(long ms)
    {
        var time = TimeSpan.FromMilliseconds(ms);
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}";
    }

    private static long ToMs(double seconds) => (long)Math.Round(seconds * 1000.0);
}

internal static class FakeResponses
{
    public static string ProbeJson(double duration, string layout, bool withText)
    {
        var textStream = withText
            ? ",{\"index\":3,\"codec_type\":\"subtitle\",\"codec_name\":\"subrip\",\"disposition\":{\"forced\":0}}"
            : string.Empty;
        return "{\"format\":{\"duration\":\"" + duration.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            "\"},\"streams\":[{\"index\":0,\"codec_type\":\"video\",\"codec_name\":\"h264\"}," +
            "{\"index\":1,\"codec_type\":\"audio\",\"codec_name\":\"aac\",\"channel_layout\":\"" + layout + "\"}" +
            textStream + "]}";
    }

    public static ProcessResult RespondBuiltInClear(string executable, IReadOnlyList<string> arguments)
    {
        if (IsProbe(executable, arguments))
        {
            return Ok(ProbeJson(3600, "5.1", withText: true));
        }

        return Ok(SubtitleTimingFakeData.SrtForWindow(StartOf(arguments)));
    }

    public static ProcessResult RespondSoundClear(string executable, IReadOnlyList<string> arguments)
    {
        if (IsProbe(executable, arguments))
        {
            return Ok(ProbeJson(3600, "5.1", withText: true));
        }

        if (HasArg(arguments, "srt"))
        {
            return Ok(string.Empty);
        }

        return Ok(SubtitleTimingFakeData.RmsForWindow(StartOf(arguments)));
    }

    public static string ProbeJsonForcedFirst() =>
        "{\"format\":{\"duration\":\"3600\"},\"streams\":[" +
        "{\"index\":0,\"codec_type\":\"video\",\"codec_name\":\"h264\"}," +
        "{\"index\":1,\"codec_type\":\"audio\",\"codec_name\":\"aac\",\"channel_layout\":\"5.1\"}," +
        "{\"index\":2,\"codec_type\":\"subtitle\",\"codec_name\":\"subrip\",\"disposition\":{\"forced\":1}}," +
        "{\"index\":3,\"codec_type\":\"subtitle\",\"codec_name\":\"subrip\",\"disposition\":{\"forced\":0}}]}";

    public static ProcessResult RespondSoundFailure(string executable, IReadOnlyList<string> arguments)
    {
        if (IsProbe(executable, arguments))
        {
            return Ok(ProbeJson(3600, "5.1", withText: false));
        }

        return new ProcessResult(false, 1, string.Empty, "boom", "NonZeroExit");
    }

    public static bool IsProbe(string executable, IReadOnlyList<string> arguments) =>
        HasArg(arguments, "-show_entries");

    public static bool HasArg(IReadOnlyList<string> arguments, string value)
    {
        foreach (var argument in arguments)
        {
            if (string.Equals(argument, value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static double StartOf(IReadOnlyList<string> arguments)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            if (string.Equals(arguments[index], "-ss", StringComparison.Ordinal) && index + 1 < arguments.Count)
            {
                return double.Parse(arguments[index + 1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return 0;
    }

    private static ProcessResult Ok(string stdout) => new(true, 0, stdout, string.Empty, null);
}
