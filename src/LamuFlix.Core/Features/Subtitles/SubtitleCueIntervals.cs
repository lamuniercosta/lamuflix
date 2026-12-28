using System;
using System.Collections.Generic;
using System.Globalization;

namespace LamuFlix.Core.Features.Subtitles;

public readonly record struct SubtitleCueInterval(long StartMs, long EndMs);

public static class SubtitleCueIntervals
{
    private const long MillisecondsPerSecond = 1000;
    private const long MillisecondsPerMinute = 60 * MillisecondsPerSecond;
    private const long MillisecondsPerHour = 60 * MillisecondsPerMinute;

    public static IReadOnlyList<SubtitleCueInterval> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var intervals = new List<SubtitleCueInterval>();
        foreach (var block in Blocks(text))
        {
            if (TryParseBlock(block, out var interval))
            {
                intervals.Add(interval);
            }
        }

        intervals.Sort(CompareIntervals);
        return intervals;
    }

    private static int CompareIntervals(SubtitleCueInterval left, SubtitleCueInterval right)
    {
        var byStart = left.StartMs.CompareTo(right.StartMs);
        return byStart != 0 ? byStart : left.EndMs.CompareTo(right.EndMs);
    }

    private static IEnumerable<List<string>> Blocks(string text)
    {
        var current = new List<string>();
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.Trim().Length == 0)
            {
                if (current.Count > 0)
                {
                    yield return current;
                    current = new List<string>();
                }

                continue;
            }

            current.Add(line);
        }

        if (current.Count > 0)
        {
            yield return current;
        }
    }

    private static bool TryParseBlock(List<string> lines, out SubtitleCueInterval interval)
    {
        interval = default;
        var timingIndex = FindTimingLine(lines);
        if (timingIndex < 0)
        {
            return false;
        }

        if (IsSkippableText(TextAfter(lines, timingIndex)))
        {
            return false;
        }

        return TryParseTimingLine(lines[timingIndex], out interval);
    }

    private static string TextAfter(List<string> lines, int timingIndex)
    {
        var parts = new List<string>();
        for (var index = timingIndex + 1; index < lines.Count; index++)
        {
            parts.Add(lines[index].Trim());
        }

        return string.Join(" ", parts).Trim();
    }

    private static int FindTimingLine(List<string> lines)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (lines[index].Contains("-->", StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsSkippableText(string text)
    {
        if (text.Length == 0)
        {
            return true;
        }

        if (IsBracketed(text))
        {
            return true;
        }

        return HasMusicMarker(text) || HasHashNote(text);
    }

    private static bool IsBracketed(string text)
    {
        if (text[0] == '[' && text[^1] == ']')
        {
            return true;
        }

        return text[0] == '(' && text[^1] == ')';
    }

    private static bool HasMusicMarker(string text) =>
        text.Contains('♪') || text.Contains('♫');

    private static bool HasHashNote(string text)
    {
        var first = text.IndexOf('#');
        return first >= 0 && text.IndexOf('#', first + 1) >= 0;
    }

    private static bool TryParseTimingLine(string line, out SubtitleCueInterval interval)
    {
        interval = default;
        var parts = line.Split("-->");
        if (parts.Length != 2)
        {
            return false;
        }

        if (!TryParseTimestamp(parts[0], out var startMs))
        {
            return false;
        }

        if (!TryParseTimestamp(FirstToken(parts[1]), out var endMs))
        {
            return false;
        }

        if (endMs <= startMs)
        {
            return false;
        }

        interval = new SubtitleCueInterval(startMs, endMs);
        return true;
    }

    private static string FirstToken(string value)
    {
        var trimmed = value.Trim();
        var separator = trimmed.IndexOf(' ');
        return separator >= 0 ? trimmed[..separator] : trimmed;
    }

    private static bool TryParseTimestamp(string token, out long milliseconds)
    {
        milliseconds = 0;
        var parts = token.Trim().Split(':');
        if (!IsTwoOrThreeParts(parts.Length))
        {
            return false;
        }

        if (!TryParseTimeOfDay(parts, out milliseconds))
        {
            return false;
        }

        return true;
    }

    private static bool IsTwoOrThreeParts(int length) => length is 2 or 3;

    private static bool TryParseTimeOfDay(string[] parts, out long milliseconds)
    {
        milliseconds = 0;
        if (!TryParseSecondsPart(parts[^1], out var secondsPart, out var fractionMs))
        {
            return false;
        }

        if (!TryParseLeadingParts(parts, out var leadingMs))
        {
            return false;
        }

        milliseconds = leadingMs + (secondsPart * MillisecondsPerSecond) + fractionMs;
        return true;
    }

    private static bool TryParseLeadingParts(string[] parts, out long leadingMs)
    {
        leadingMs = 0;
        if (parts.Length == 2)
        {
            return TryParseComponent(parts[0], out leadingMs);
        }

        return TryParseHoursAndMinutes(parts[0], parts[1], out leadingMs);
    }

    private static bool TryParseHoursAndMinutes(string hours, string minutes, out long leadingMs)
    {
        leadingMs = 0;
        if (!TryParseComponent(hours, out var hourValue))
        {
            return false;
        }

        if (!TryParseComponent(minutes, out var minuteValue))
        {
            return false;
        }

        leadingMs = (hourValue * MillisecondsPerHour) + (minuteValue * MillisecondsPerMinute);
        return true;
    }

    private static bool TryParseSecondsPart(string part, out long seconds, out long fractionMs)
    {
        seconds = 0;
        fractionMs = 0;
        var separator = SeparatorIndex(part);
        if (separator < 0)
        {
            return TryParseComponent(part, out seconds);
        }

        if (!TryParseComponent(part[..separator], out seconds))
        {
            return false;
        }

        return TryParseFraction(part[(separator + 1)..], out fractionMs);
    }

    private static int SeparatorIndex(string part)
    {
        var comma = part.IndexOf(',');
        return comma >= 0 ? comma : part.IndexOf('.');
    }

    private static bool TryParseFraction(string fraction, out long milliseconds)
    {
        milliseconds = 0;
        if (fraction.Length == 0)
        {
            return false;
        }

        var padded = fraction.Length >= 3 ? fraction[..3] : fraction.PadRight(3, '0');
        return TryParseComponent(padded, out milliseconds);
    }

    private static bool TryParseComponent(string part, out long value)
    {
        value = 0;
        var trimmed = part.Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        return long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
