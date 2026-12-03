using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record SubtitleTrackRankingEntry(
    SubtitleTrack Track,
    SubtitleDownloadProvenance? Provenance);

public static class SubtitleTrackRanking
{
    private static readonly IComparer<SubtitleTrackRankingEntry> RankingComparer =
        Comparer<SubtitleTrackRankingEntry>.Create(Compare);

    public static ImmutableList<SubtitleTrack> Rank(IEnumerable<SubtitleTrackRankingEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return
        [
            .. entries
                .Select((entry, index) => new RankedEntry(entry, index))
                .GroupBy(item => item.Value.Track.Language, StringComparer.Ordinal)
                .SelectMany(group => group
                    .OrderBy(item => item.Value, RankingComparer)
                    .ThenBy(item => item.Index))
                .Select(item => Project(item.Value)),
        ];
    }

    private static SubtitleTrack Project(SubtitleTrackRankingEntry entry) =>
        entry.Track with
        {
            Provider = NullIfBlank(entry.Provenance?.ProviderId),
            ReleaseName = NullIfBlank(entry.Provenance?.ReleaseName),
        };

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static int Compare(SubtitleTrackRankingEntry left, SubtitleTrackRankingEntry right)
    {
        if (left.Provenance is { } leftProvenance)
        {
            if (right.Provenance is { } rightProvenance)
            {
                var byHash = CompareHash(leftProvenance, rightProvenance);
                if (byHash != 0)
                {
                    return byHash;
                }

                var byScore = CompareScores(leftProvenance, rightProvenance);
                if (byScore.HasValue)
                {
                    return byScore.Value;
                }

                return CompareRecency(leftProvenance, rightProvenance);
            }
        }

        return ComparePresence(left.Provenance, right.Provenance) ?? 0;
    }

    private static int? ComparePresence(SubtitleDownloadProvenance? left, SubtitleDownloadProvenance? right)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return 1;
        }

        if (right is null)
        {
            return -1;
        }

        return null;
    }

    private static int CompareHash(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right) =>
        right.MatchesMovieHash.CompareTo(left.MatchesMovieHash);

    private static int? CompareScores(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right)
    {
        var presence = CompareScorePresence(left.MatchPercent, right.MatchPercent);
        if (presence.HasValue)
        {
            return presence.Value;
        }

        return CompareKnownScores(left.MatchPercent, right.MatchPercent);
    }

    private static int? CompareScorePresence(int? left, int? right)
    {
        if (left.HasValue != right.HasValue)
        {
            return left.HasValue ? -1 : 1;
        }

        return null;
    }

    private static int? CompareKnownScores(int? left, int? right)
    {
        if (left is { } knownLeft && right is { } knownRight && knownLeft != knownRight)
        {
            return knownRight.CompareTo(knownLeft);
        }

        return null;
    }

    private static int CompareRecency(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right) =>
        right.DownloadedAtUtc.CompareTo(left.DownloadedAtUtc);

    private sealed record RankedEntry(SubtitleTrackRankingEntry Value, int Index);
}
