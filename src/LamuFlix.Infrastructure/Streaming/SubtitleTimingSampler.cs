using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Infrastructure.Thumbnails;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed record SubtitleTimingOutcome(
    bool Clear,
    int DelayMs,
    string Kind,
    double ShiftSeconds,
    double Correlation,
    double RivalCorrelation,
    int AgreeingWindows);

internal sealed class SubtitleTimingSampler(IProcessRunner runner, string ffmpegPath)
{
    private const int StepsPerWindow = 2400;
    private const double MinimumDurationSeconds = 30 * 60;
    private const string RmsPrefix = "lavfi.astats.Overall.RMS_level=";
    private const double SilentDb = -90.0;

    private static string[] TextCodecs => ["subrip", "ass", "ssa", "mov_text", "webvtt"];
    private static int[] WindowPercents => [10, 28, 46, 64, 82];

    private static TimeSpan CommandTimeout => TimeSpan.FromMinutes(3);

    public async Task<SubtitleTimingOutcome> MeasureAsync(
        string videoPath,
        string subtitlePath,
        CancellationToken cancellationToken)
    {
        var probe = await ProbeAsync(videoPath, cancellationToken).ConfigureAwait(false);
        if (probe.DurationSeconds < MinimumDurationSeconds)
        {
            return UnclearOutcome("None");
        }

        var cues = ReadCues(subtitlePath);
        var starts = WindowStarts(probe.DurationSeconds);
        var builtIn = await TryBuiltInAsync(videoPath, probe, cues, starts, cancellationToken).ConfigureAwait(false);
        if (builtIn is not null)
        {
            return builtIn;
        }

        return await MeasureSoundAsync(videoPath, probe, cues, starts, cancellationToken).ConfigureAwait(false);
    }

    private static SubtitleTimingOutcome UnclearOutcome(string kind) =>
        new(false, 0, kind, 0, 0, 0, 0);

    private static SubtitleTimingOutcome ToOutcome(SubtitleTimingMatch match, string kind) =>
        new(match.Clear, -match.LateMs, kind, match.BestShiftSeconds, match.BestCorrelation, match.RivalCorrelation, match.AgreeingWindows);

    private static IReadOnlyList<SubtitleCueInterval> ReadCues(string subtitlePath) =>
        SubtitleCueIntervals.Read(SubtitleTextDecoder.Decode(File.ReadAllBytes(subtitlePath)));

    private static double[] WindowStarts(double durationSeconds)
    {
        var starts = new double[WindowPercents.Length];
        for (var index = 0; index < WindowPercents.Length; index++)
        {
            starts[index] = durationSeconds * WindowPercents[index] / 100.0;
        }

        return starts;
    }

    private async Task<SubtitleTimingOutcome?> TryBuiltInAsync(
        string videoPath,
        ProbeInfo probe,
        IReadOnlyList<SubtitleCueInterval> cues,
        double[] starts,
        CancellationToken cancellationToken)
    {
        if (probe.TextStreamIndex is null)
        {
            return null;
        }

        var windows = await BuildBuiltInWindowsAsync(videoPath, probe.TextStreamIndex.Value, starts, cancellationToken)
            .ConfigureAwait(false);
        if (windows is null)
        {
            return null;
        }

        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);
        return match.Clear ? ToOutcome(match, "BuiltInSubtitle") : null;
    }

    private async Task<SubtitleTimingOutcome> MeasureSoundAsync(
        string videoPath,
        ProbeInfo probe,
        IReadOnlyList<SubtitleCueInterval> cues,
        double[] starts,
        CancellationToken cancellationToken)
    {
        var windows = await BuildSoundWindowsAsync(videoPath, probe.AudioChannelLayout, starts, cancellationToken)
            .ConfigureAwait(false);
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.Sound);
        return ToOutcome(match, "Sound");
    }

    private async Task<List<SubtitleTimingWindow>?> BuildBuiltInWindowsAsync(
        string videoPath,
        int streamIndex,
        double[] starts,
        CancellationToken cancellationToken)
    {
        var windows = new List<SubtitleTimingWindow>();
        foreach (var start in starts)
        {
            var window = await BuildBuiltInWindowAsync(videoPath, streamIndex, start, cancellationToken)
                .ConfigureAwait(false);
            if (window is null)
            {
                return null;
            }

            windows.Add(window);
        }

        return windows;
    }

    private async Task<SubtitleTimingWindow?> BuildBuiltInWindowAsync(
        string videoPath,
        int streamIndex,
        double startSeconds,
        CancellationToken cancellationToken)
    {
        var result = await RunAsync(ffmpegPath, BuiltInArguments(videoPath, streamIndex, startSeconds), cancellationToken)
            .ConfigureAwait(false);
        if (!result.Success)
        {
            return null;
        }

        var reference = ReferenceFromCues(SubtitleCueIntervals.Read(result.StandardOutput), startSeconds);
        return new SubtitleTimingWindow(startSeconds, reference, SubtitleReferenceKind.BuiltInSubtitle);
    }

    internal static double[] ReferenceFromCues(IReadOnlyList<SubtitleCueInterval> cues, double startSeconds)
    {
        var reference = new double[StepsPerWindow];
        var windowStartMs = (long)Math.Round(startSeconds * 1000);
        foreach (var cue in cues)
        {
            MarkReference(reference, cue, windowStartMs);
        }

        return reference;
    }

    private static void MarkReference(double[] reference, SubtitleCueInterval cue, long windowStartMs)
    {
        var first = Math.Clamp(CeilingSteps(cue.StartMs - windowStartMs), 0, reference.Length);
        var last = Math.Clamp(CeilingSteps(cue.EndMs - windowStartMs), 0, reference.Length);
        for (var step = first; step < last; step++)
        {
            reference[step] = 1;
        }
    }

    private static int CeilingSteps(long offsetMs)
    {
        if (offsetMs <= 0)
        {
            return (int)(offsetMs / 100);
        }

        return (int)((offsetMs + 99) / 100);
    }

    private async Task<List<SubtitleTimingWindow>> BuildSoundWindowsAsync(
        string videoPath,
        string? channelLayout,
        double[] starts,
        CancellationToken cancellationToken)
    {
        var windows = new List<SubtitleTimingWindow>();
        foreach (var start in starts)
        {
            windows.Add(await BuildSoundWindowAsync(videoPath, channelLayout, start, cancellationToken).ConfigureAwait(false));
        }

        return windows;
    }

    private async Task<SubtitleTimingWindow> BuildSoundWindowAsync(
        string videoPath,
        string? channelLayout,
        double startSeconds,
        CancellationToken cancellationToken)
    {
        var result = await RunAsync(ffmpegPath, SoundArguments(videoPath, channelLayout, startSeconds), cancellationToken)
            .ConfigureAwait(false);
        if (!result.Success)
        {
            throw new InvalidOperationException("Sound sampling failed.");
        }

        var reference = ParseRmsLevels(result.StandardOutput);
        if (reference.Length == 0)
        {
            throw new InvalidOperationException("Sound sampling produced no levels.");
        }

        return new SubtitleTimingWindow(startSeconds, reference, SubtitleReferenceKind.Sound);
    }

    internal static double[] ParseRmsLevels(string output)
    {
        var values = new List<double>();
        foreach (var line in output.Split('\n'))
        {
            if (TryParseLevel(line.Trim(), out var level))
            {
                values.Add(level);
            }
        }

        return PadLevels(values);
    }

    private static double[] PadLevels(List<double> values)
    {
        var result = new double[StepsPerWindow];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = index < values.Count ? values[index] : SilentDb;
        }

        return result;
    }

    private static bool TryParseLevel(string line, out double level)
    {
        level = SilentDb;
        if (!line.StartsWith(RmsPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return TryParseLevelValue(line[RmsPrefix.Length..], out level);
    }

    private static bool TryParseLevelValue(string value, out double level)
    {
        level = SilentDb;
        if (string.Equals(value, "-inf", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out level);
    }

    private async Task<ProbeInfo> ProbeAsync(string videoPath, CancellationToken cancellationToken)
    {
        var result = await RunAsync(ResolveFfprobePath(), ProbeArguments(videoPath), cancellationToken).ConfigureAwait(false);
        if (!result.Success)
        {
            throw new InvalidOperationException("Probe failed.");
        }

        return TryParseProbe(result.StandardOutput, out var probe) && probe is not null
            ? probe
            : throw new InvalidOperationException("Probe output could not be read.");
    }

    private Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        runner.RunAsync(executable, arguments, CommandTimeout, cancellationToken);

    private string ResolveFfprobePath()
    {
        var directory = Path.GetDirectoryName(ffmpegPath);
        if (string.IsNullOrEmpty(directory))
        {
            return "ffprobe";
        }

        return Path.Combine(directory, "ffprobe" + Path.GetExtension(ffmpegPath));
    }

    internal static IReadOnlyList<string> ProbeArguments(string videoPath) =>
    [
        "-v",
        "error",
        "-show_entries",
        "format=duration:stream=index,codec_type,codec_name,channel_layout:stream_disposition=forced",
        "-of",
        "json",
        videoPath,
    ];

    internal static IReadOnlyList<string> BuiltInArguments(string videoPath, int streamIndex, double startSeconds) =>
    [
        "-nostdin",
        "-v",
        "error",
        "-ss",
        FormatSeconds(startSeconds),
        "-copyts",
        "-start_at_zero",
        "-i",
        videoPath,
        "-map",
        string.Concat("0:", streamIndex.ToString(CultureInfo.InvariantCulture)),
        "-to",
        FormatSeconds(startSeconds + 240),
        "-f",
        "srt",
        "-",
    ];

    internal static IReadOnlyList<string> SoundArguments(string videoPath, string? channelLayout, double startSeconds) =>
    [
        "-nostdin",
        "-v",
        "error",
        "-ss",
        FormatSeconds(startSeconds),
        "-t",
        "240",
        "-i",
        videoPath,
        "-map",
        "0:a:0",
        "-vn",
        "-sn",
        "-threads",
        "1",
        "-af",
        FilterChain(channelLayout),
        "-f",
        "null",
        "-",
    ];

    private static string SoundFilter(string? channelLayout) =>
        HasFrontCentre(channelLayout) ? "pan=mono|c0=FC" : "aformat=channel_layouts=mono";

    private static string FilterChain(string? channelLayout) =>
        string.Concat(
            SoundFilter(channelLayout),
            ",highpass=f=200,lowpass=f=3500,aresample=8000,asetnsamples=n=800:p=0,astats=metadata=1:reset=1,ametadata=mode=print:key=lavfi.astats.Overall.RMS_level:file=-");

    private static bool HasFrontCentre(string? layout)
    {
        if (string.IsNullOrEmpty(layout) || layout.Length < 2)
        {
            return false;
        }

        return layout[1] == '.' && IsCentreLayout(layout[0]);
    }

    private static bool IsCentreLayout(char first) => first is '3' or '5' or '6' or '7';

    private static string FormatSeconds(double seconds) =>
        seconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static bool TryParseProbe(string json, out ProbeInfo? probe)
    {
        probe = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!TryReadDuration(document.RootElement, out var duration))
            {
                return false;
            }

            probe = ReadStreams(document.RootElement, duration);
            return probe is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadDuration(JsonElement root, out double duration)
    {
        duration = 0;
        if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!format.TryGetProperty("duration", out var durationElement))
        {
            return false;
        }

        return TryReadDouble(durationElement, out duration) && duration > 0;
    }

    private static ProbeInfo? ReadStreams(JsonElement root, double duration)
    {
        if (!root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var textIndex = (int?)null;
        var layout = default(string);
        var position = 0;
        foreach (var stream in streams.EnumerateArray())
        {
            ReadStream(stream, position, ref textIndex, ref layout);
            position++;
        }

        return new ProbeInfo(duration, textIndex, layout);
    }

    private static void ReadStream(JsonElement stream, int position, ref int? textIndex, ref string? layout)
    {
        if (IsTextSubtitle(stream) && textIndex is null)
        {
            textIndex = StreamIndexOf(stream, position);
        }

        if (IsFirstAudio(stream) && layout is null)
        {
            layout = ChannelLayoutOf(stream);
        }
    }

    private static bool IsFirstAudio(JsonElement stream) =>
        StringProperty(stream, "codec_type") == "audio";

    private static bool IsTextSubtitle(JsonElement stream)
    {
        if (StringProperty(stream, "codec_type") != "subtitle")
        {
            return false;
        }

        if (ReadForced(stream))
        {
            return false;
        }

        return IsTextCodec(StringProperty(stream, "codec_name"));
    }

    private static bool IsTextCodec(string? codec)
    {
        if (codec is null)
        {
            return false;
        }

        foreach (var candidate in TextCodecs)
        {
            if (string.Equals(codec, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ReadForced(JsonElement stream)
    {
        if (!stream.TryGetProperty("disposition", out var disposition) || disposition.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!disposition.TryGetProperty("forced", out var flag))
        {
            return false;
        }

        return FlagIsSet(flag);
    }

    private static bool FlagIsSet(JsonElement flag) =>
        flag.ValueKind switch
        {
            JsonValueKind.Number => flag.TryGetInt32(out var value) && value != 0,
            JsonValueKind.True => true,
            _ => false,
        };

    private static int StreamIndexOf(JsonElement stream, int position)
    {
        if (stream.TryGetProperty("index", out var index) && index.ValueKind == JsonValueKind.Number
            && index.TryGetInt32(out var value))
        {
            return value;
        }

        return position;
    }

    private static string? ChannelLayoutOf(JsonElement stream) =>
        StringProperty(stream, "channel_layout");

    private static string? StringProperty(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static bool TryReadDouble(JsonElement element, out double value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetDouble(out value);
        }

        return element.ValueKind == JsonValueKind.String
            && double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private sealed record ProbeInfo(double DurationSeconds, int? TextStreamIndex, string? AudioChannelLayout);
}
