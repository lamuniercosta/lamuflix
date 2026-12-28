using System;
using System.Collections.Generic;

namespace LamuFlix.Core.Features.Subtitles;

public enum SubtitleReferenceKind
{
    Sound,
    BuiltInSubtitle,
}

public sealed record SubtitleTimingWindow(double StartSeconds, double[] Reference, SubtitleReferenceKind Kind);

public sealed record SubtitleTimingLimits(double MinimumCorrelation, double Margin, int RequiredAgreeingWindows)
{
    public static SubtitleTimingLimits Sound => new(0.18, 0.08, 3);

    public static SubtitleTimingLimits BuiltInSubtitle => new(0.40, 0.10, 3);
}

public sealed record SubtitleTimingMatch(
    bool Clear,
    int LateMs,
    double BestShiftSeconds,
    double BestCorrelation,
    double RivalCorrelation,
    int AgreeingWindows,
    int UsableWindows);

public static class SubtitleTimingMatcher
{
    private const int StepMs = 100;
    private const int MaxShiftSteps = 600;
    private const int PadSteps = 600;
    private const int RivalDistanceSteps = 20;
    private const int AgreeDistanceSteps = 5;
    private const int MinimumCueMsPerWindow = 5000;
    private const int MinimumUsableWindows = 3;
    private const double EdgeShiftSeconds = 59.5;
    private const int AlreadyRightMs = 500;
    private const double SoundFloorDb = -90.0;
    private const int DetrendHalfWindowSteps = 150;

    public static SubtitleTimingMatch Match(
        IReadOnlyList<SubtitleCueInterval> cues,
        IReadOnlyList<SubtitleTimingWindow> windows,
        SubtitleTimingLimits limits)
    {
        ArgumentNullException.ThrowIfNull(cues);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(limits);

        var prepared = PrepareUsable(cues, windows);
        if (prepared.Count < MinimumUsableWindows)
        {
            return Unclear(prepared.Count, 0, 0, 0, 0);
        }

        var scan = ScanShifts(prepared);
        var agreeing = CountAgreeing(prepared, scan);
        var clear = IsClear(scan, agreeing, limits);
        return BuildResult(scan, agreeing, prepared.Count, clear);
    }

    private static SubtitleTimingMatch Unclear(
        int usable,
        double shift,
        double correlation,
        double rival,
        int agreeing) =>
        new(false, 0, shift, correlation, rival, agreeing, usable);

    private static SubtitleTimingMatch BuildResult(ShiftScan scan, int agreeing, int usable, bool clear)
    {
        var lateMs = clear ? LateMilliseconds(scan.BestStep) : 0;
        return new SubtitleTimingMatch(
            clear,
            lateMs,
            scan.BestStep * StepMs / 1000.0,
            scan.BestCorrelation,
            scan.RivalCorrelation,
            agreeing,
            usable);
    }

    private static bool IsClear(ShiftScan scan, int agreeing, SubtitleTimingLimits limits)
    {
        if (Math.Abs(scan.BestStep * StepMs / 1000.0) >= EdgeShiftSeconds)
        {
            return false;
        }

        if (scan.BestCorrelation < limits.MinimumCorrelation)
        {
            return false;
        }

        if (scan.BestCorrelation - scan.RivalCorrelation < limits.Margin)
        {
            return false;
        }

        return agreeing >= limits.RequiredAgreeingWindows;
    }

    private static int LateMilliseconds(int bestStep)
    {
        var lateMs = bestStep * StepMs;
        return Math.Abs(lateMs) <= AlreadyRightMs ? 0 : lateMs;
    }

    private static List<PreparedWindow> PrepareUsable(
        IReadOnlyList<SubtitleCueInterval> cues,
        IReadOnlyList<SubtitleTimingWindow> windows)
    {
        var usable = new List<PreparedWindow>();
        foreach (var window in windows)
        {
            var prepared = Prepare(cues, window);
            if (prepared is not null)
            {
                usable.Add(prepared);
            }
        }

        return usable;
    }

    private static PreparedWindow? Prepare(IReadOnlyList<SubtitleCueInterval> cues, SubtitleTimingWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(window.Reference);

        var reference = Transform(window);
        if (!HasVariance(reference) || CueMsInWindow(cues, window) < MinimumCueMsPerWindow)
        {
            return null;
        }

        return new PreparedWindow(reference, BuildExtended(cues, window, reference.Length));
    }

    private static double[] Transform(SubtitleTimingWindow window) =>
        window.Kind == SubtitleReferenceKind.Sound ? DetrendSound(window.Reference) : window.Reference;

    private static bool HasVariance(double[] reference)
    {
        if (reference.Length == 0)
        {
            return false;
        }

        var stats = ComputeStatistics(reference);
        return stats.VarianceNumerator > 0;
    }

    private static int CueMsInWindow(IReadOnlyList<SubtitleCueInterval> cues, SubtitleTimingWindow window)
    {
        var startMs = ToMs(window.StartSeconds);
        var endMs = startMs + (window.Reference.Length * StepMs);
        var total = 0;
        foreach (var cue in cues)
        {
            total += OverlapMs(cue, startMs, endMs);
        }

        return total;
    }

    private static int OverlapMs(SubtitleCueInterval cue, long startMs, long endMs)
    {
        var overlapStart = Math.Max(cue.StartMs, startMs);
        var overlapEnd = Math.Min(cue.EndMs, endMs);
        return overlapEnd > overlapStart ? (int)(overlapEnd - overlapStart) : 0;
    }

    private static bool[] BuildExtended(
        IReadOnlyList<SubtitleCueInterval> cues,
        SubtitleTimingWindow window,
        int referenceLength)
    {
        var extended = new bool[referenceLength + (2 * PadSteps)];
        var extendedStartMs = ToMs(window.StartSeconds) - (PadSteps * StepMs);
        foreach (var cue in cues)
        {
            MarkCue(extended, cue, extendedStartMs);
        }

        return extended;
    }

    private static void MarkCue(bool[] extended, SubtitleCueInterval cue, long extendedStartMs)
    {
        var first = FirstStep(cue.StartMs, extendedStartMs, extended.Length);
        var last = LastStep(cue.EndMs, extendedStartMs, extended.Length);
        for (var step = first; step < last; step++)
        {
            extended[step] = true;
        }
    }

    private static int FirstStep(long cueStartMs, long extendedStartMs, int length)
    {
        var step = CeilingSteps(cueStartMs - extendedStartMs);
        return Math.Clamp(step, 0, length);
    }

    private static int LastStep(long cueEndMs, long extendedStartMs, int length)
    {
        var step = CeilingSteps(cueEndMs - extendedStartMs);
        return Math.Clamp(step, 0, length);
    }

    private static int CeilingSteps(long offsetMs)
    {
        if (offsetMs <= 0)
        {
            return (int)(offsetMs / StepMs);
        }

        return (int)((offsetMs + StepMs - 1) / StepMs);
    }

    private static long ToMs(double seconds) => (long)Math.Round(seconds * 1000.0);

    private static double[] DetrendSound(double[] raw)
    {
        var floored = FloorSound(raw);
        var prefix = PrefixSums(floored);
        var result = new double[floored.Length];
        for (var index = 0; index < floored.Length; index++)
        {
            result[index] = floored[index] - CentredAverage(prefix, index, floored.Length);
        }

        return result;
    }

    private static double[] FloorSound(double[] raw)
    {
        var floored = new double[raw.Length];
        for (var index = 0; index < raw.Length; index++)
        {
            floored[index] = Math.Max(raw[index], SoundFloorDb);
        }

        return floored;
    }

    private static double[] PrefixSums(double[] values)
    {
        var prefix = new double[values.Length + 1];
        for (var index = 0; index < values.Length; index++)
        {
            prefix[index + 1] = prefix[index] + values[index];
        }

        return prefix;
    }

    private static double CentredAverage(double[] prefix, int index, int length)
    {
        var lo = Math.Max(0, index - DetrendHalfWindowSteps);
        var hi = Math.Min(length, index + DetrendHalfWindowSteps);
        return (prefix[hi] - prefix[lo]) / (hi - lo);
    }

    private static ShiftScan ScanShifts(List<PreparedWindow> prepared)
    {
        var windowStats = new ReferenceStatistics[prepared.Count];
        for (var index = 0; index < prepared.Count; index++)
        {
            windowStats[index] = ComputeStatistics(prepared[index].Reference);
        }

        var totals = SumStats(windowStats);
        var perWindowCorrelations = new double[prepared.Count][];
        for (var index = 0; index < prepared.Count; index++)
        {
            perWindowCorrelations[index] = new double[(2 * MaxShiftSteps) + 1];
        }

        var pooled = new double[(2 * MaxShiftSteps) + 1];
        FillCorrelations(prepared, windowStats, totals, perWindowCorrelations, pooled);
        return Summarise(prepared, perWindowCorrelations, pooled);
    }

    private static void FillCorrelations(
        List<PreparedWindow> prepared,
        ReferenceStatistics[] windowStats,
        ReferenceStatistics totals,
        double[][] perWindowCorrelations,
        double[] pooled)
    {
        for (var stepIndex = 0; stepIndex < pooled.Length; stepIndex++)
        {
            var shiftStep = stepIndex - MaxShiftSteps;
            pooled[stepIndex] = PooledCorrelation(prepared, windowStats, totals, perWindowCorrelations, stepIndex, shiftStep);
        }
    }

    private static double PooledCorrelation(
        List<PreparedWindow> prepared,
        ReferenceStatistics[] windowStats,
        ReferenceStatistics totals,
        double[][] perWindowCorrelations,
        int stepIndex,
        int shiftStep)
    {
        var onCount = 0;
        var onReferenceSum = 0.0;
        for (var index = 0; index < prepared.Count; index++)
        {
            var sums = WindowSums(prepared[index], shiftStep);
            onCount += sums.OnCount;
            onReferenceSum += sums.OnReferenceSum;
            perWindowCorrelations[index][stepIndex] =
                Pearson(sums.OnCount, sums.OnReferenceSum, windowStats[index]);
        }

        return Pearson(onCount, onReferenceSum, totals);
    }

    private static int CountAgreeing(List<PreparedWindow> prepared, ShiftScan scan)
    {
        var agreeing = 0;
        for (var index = 0; index < prepared.Count; index++)
        {
            if (IsAgreeing(scan.PerWindowBestSteps[index], scan.BestStep))
            {
                agreeing++;
            }
        }

        return agreeing;
    }

    private static bool IsAgreeing(int windowBestStep, int bestStep) =>
        Math.Abs(windowBestStep - bestStep) <= AgreeDistanceSteps;

    private static ShiftScan Summarise(List<PreparedWindow> prepared, double[][] perWindow, double[] pooled)
    {
        var bestIndex = BestIndex(pooled);
        var bestStep = bestIndex - MaxShiftSteps;
        return new ShiftScan(
            bestStep,
            pooled[bestIndex],
            ComputeRivalCorrelation(pooled, bestStep),
            FindPerWindowBestSteps(perWindow, prepared.Count));
    }

    private static int[] FindPerWindowBestSteps(double[][] perWindow, int count)
    {
        var bestSteps = new int[count];
        for (var index = 0; index < count; index++)
        {
            bestSteps[index] = BestIndex(perWindow[index]) - MaxShiftSteps;
        }

        return bestSteps;
    }

    private static double ComputeRivalCorrelation(double[] pooled, int bestStep)
    {
        var rival = double.NegativeInfinity;
        for (var index = 0; index < pooled.Length; index++)
        {
            if (IsRival(index - MaxShiftSteps, bestStep))
            {
                rival = Math.Max(rival, pooled[index]);
            }
        }

        return double.IsNegativeInfinity(rival) ? 0 : rival;
    }

    private static bool IsRival(int shiftStep, int bestStep) =>
        Math.Abs(shiftStep - bestStep) > RivalDistanceSteps;

    private static int BestIndex(double[] correlations)
    {
        var bestIndex = 0;
        for (var index = 1; index < correlations.Length; index++)
        {
            if (IsBetter(index, correlations[index], bestIndex, correlations[bestIndex]))
            {
                bestIndex = index;
            }
        }

        return bestIndex;
    }

    private static bool IsBetter(int candidate, double candidateCorrelation, int best, double bestCorrelation)
    {
        if (candidateCorrelation > bestCorrelation)
        {
            return true;
        }

        return IsTieCloserToZero(candidate, candidateCorrelation, best, bestCorrelation);
    }

    private static bool IsTieCloserToZero(
        int candidateIndex,
        double candidateCorrelation,
        int bestIndex,
        double bestCorrelation)
    {
        // ReSharper disable once CompareOfFloatsByEqualityOperator // exact equality is intended, only a true tie is broken towards zero
        if (candidateCorrelation != bestCorrelation)
        {
            return false;
        }

        return Math.Abs(candidateIndex - MaxShiftSteps) < Math.Abs(bestIndex - MaxShiftSteps);
    }

    private static WindowSumValues WindowSums(PreparedWindow window, int shiftStep)
    {
        var offset = PadSteps + shiftStep;
        var onCount = 0;
        var onReferenceSum = 0.0;
        var reference = window.Reference;
        var extended = window.ExtendedOnScreen;
        for (var index = 0; index < reference.Length; index++)
        {
            if (extended[offset + index])
            {
                onCount++;
                onReferenceSum += reference[index];
            }
        }

        return new WindowSumValues(onCount, onReferenceSum);
    }

    private static double Pearson(int onCount, double onReferenceSum, ReferenceStatistics stats)
    {
        var numerator = (stats.Count * onReferenceSum) - (onCount * stats.Sum);
        var onVariance = (stats.Count * onCount) - ((double)onCount * onCount);
        var denominator = Math.Sqrt(onVariance * stats.VarianceNumerator);
        return denominator > 0 ? numerator / denominator : 0;
    }

    private static ReferenceStatistics ComputeStatistics(double[] values)
    {
        var sum = 0.0;
        var sumSquares = 0.0;
        foreach (var value in values)
        {
            sum += value;
            sumSquares += value * value;
        }

        return new ReferenceStatistics(values.Length, sum, sumSquares);
    }

    private static ReferenceStatistics SumStats(ReferenceStatistics[] stats)
    {
        var count = 0;
        var sum = 0.0;
        var sumSquares = 0.0;
        foreach (var entry in stats)
        {
            count += entry.Count;
            sum += entry.Sum;
            sumSquares += entry.SumSquares;
        }

        return new ReferenceStatistics(count, sum, sumSquares);
    }

    private readonly record struct ReferenceStatistics(int Count, double Sum, double SumSquares)
    {
        public double VarianceNumerator => (Count * SumSquares) - (Sum * Sum);
    }

    private readonly record struct WindowSumValues(int OnCount, double OnReferenceSum);

    private sealed record ShiftScan(
        int BestStep,
        double BestCorrelation,
        double RivalCorrelation,
        int[] PerWindowBestSteps);

    private sealed record PreparedWindow(double[] Reference, bool[] ExtendedOnScreen);
}
