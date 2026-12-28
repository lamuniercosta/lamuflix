using System;
using System.Collections.Generic;
using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleTimingMatcherTests
{
    private const int WindowSteps = 2400;
    private static readonly double[] Starts = [200, 700, 1200, 1700, 2200];

    [Fact]
    public void Match_FileEarlyBy8Point2Seconds_FindsNegativeLate()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, _ => -8.2);
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeTrue();
        match.LateMs.ShouldBe(-8200);
    }

    [Fact]
    public void Match_FileLateBy13SecondsSound_FindsPositiveLate()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, _ => 13.0);
        var windows = SoundWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.Sound);

        // assert
        match.Clear.ShouldBeTrue();
        match.LateMs.ShouldBe(13000);
    }

    [Fact]
    public void Match_NoShift_FindsZero()
    {
        // arrange
        var speech = Speech();
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(speech, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeTrue();
        match.LateMs.ShouldBe(0);
    }

    [Fact]
    public void Match_SmallShiftWithinTolerance_ReportsZero()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, _ => 0.4);
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeTrue();
        match.LateMs.ShouldBe(0);
    }

    [Fact]
    public void Match_NoisyReference_IsUnclear()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, _ => 5.0);
        var windows = NoisyWindows();

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeFalse();
        match.LateMs.ShouldBe(0);
    }

    [Fact]
    public void Match_Drift23976To25_IsUnclear()
    {
        // arrange
        var speech = Speech();
        var cues = Drifted(speech);
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeFalse();
    }

    [Fact]
    public void Match_TwoHalvesWithDifferentShifts_IsUnclear()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, startSeconds => startSeconds < 1200 ? -8.0 : 13.0);
        var windows = BuiltInWindows(speech, [300, 800, 1080, 1700, 2200]);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeFalse();
    }

    [Fact]
    public void Match_TooFewCues_IsUnclear()
    {
        // arrange
        var speech = Speech();
        var cues = new List<SubtitleCueInterval>
        {
            new(210_000, 214_000),
            new(710_000, 714_000),
        };
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeFalse();
        match.UsableWindows.ShouldBeLessThan(3);
    }

    [Fact]
    public void Match_ShiftAtEdge_IsUnclear()
    {
        // arrange
        var speech = Speech();
        var cues = Shifted(speech, _ => 60.0);
        var windows = BuiltInWindows(speech);

        // act
        var match = SubtitleTimingMatcher.Match(cues, windows, SubtitleTimingLimits.BuiltInSubtitle);

        // assert
        match.Clear.ShouldBeFalse();
    }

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

    private static List<SubtitleCueInterval> Shifted(
        List<SubtitleCueInterval> speech,
        Func<double, double> shiftAt)
    {
        var cues = new List<SubtitleCueInterval>();
        foreach (var cue in speech)
        {
            var shiftMs = (long)Math.Round(shiftAt(cue.StartMs / 1000.0) * 1000.0);
            cues.Add(new SubtitleCueInterval(cue.StartMs + shiftMs, cue.EndMs + shiftMs));
        }

        return cues;
    }

    private static List<SubtitleCueInterval> Drifted(List<SubtitleCueInterval> speech) =>
        Shifted(speech, startSeconds => startSeconds * ((25.0 / 23.976) - 1.0));

    private static List<SubtitleTimingWindow> BuiltInWindows(
        List<SubtitleCueInterval> speech,
        double[]? starts = null)
    {
        var windows = new List<SubtitleTimingWindow>();
        foreach (var start in starts ?? Starts)
        {
            windows.Add(new SubtitleTimingWindow(start, BinaryReference(speech, start), SubtitleReferenceKind.BuiltInSubtitle));
        }

        return windows;
    }

    private static List<SubtitleTimingWindow> SoundWindows(List<SubtitleCueInterval> speech)
    {
        var windows = new List<SubtitleTimingWindow>();
        foreach (var start in Starts)
        {
            windows.Add(new SubtitleTimingWindow(start, LevelReference(speech, start), SubtitleReferenceKind.Sound));
        }

        return windows;
    }

    private static List<SubtitleTimingWindow> NoisyWindows()
    {
        var random = new Random(7);
        var windows = new List<SubtitleTimingWindow>();
        foreach (var start in Starts)
        {
            var reference = new double[WindowSteps];
            for (var index = 0; index < reference.Length; index++)
            {
                reference[index] = random.NextDouble() < 0.3 ? 1 : 0;
            }

            windows.Add(new SubtitleTimingWindow(start, reference, SubtitleReferenceKind.BuiltInSubtitle));
        }

        return windows;
    }

    private static double[] BinaryReference(List<SubtitleCueInterval> speech, double startSeconds)
    {
        var reference = new double[WindowSteps];
        foreach (var cue in speech)
        {
            Mark(reference, cue, startSeconds);
        }

        return reference;
    }

    private static double[] LevelReference(List<SubtitleCueInterval> speech, double startSeconds)
    {
        var binary = BinaryReference(speech, startSeconds);
        var reference = new double[WindowSteps];
        for (var index = 0; index < reference.Length; index++)
        {
            reference[index] = binary[index] > 0 ? -25.0 : -88.0;
        }

        return reference;
    }

    private static void Mark(double[] reference, SubtitleCueInterval cue, double startSeconds)
    {
        var windowStartMs = ToMs(startSeconds);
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

    private static long ToMs(double seconds) => (long)Math.Round(seconds * 1000.0);
}
