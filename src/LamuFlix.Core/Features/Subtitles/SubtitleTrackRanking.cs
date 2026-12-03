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
        entry.Track.WithProvenance(entry.Provenance);

    private static int Compare(SubtitleTrackRankingEntry left, SubtitleTrackRankingEntry right)
    {
        if (left.Provenance is null && right.Provenance is null)
        {
            return 0;
        }

        if (left.Provenance is null)
        {
            return 1;
        }

        if (right.Provenance is null)
        {
            return -1;
        }

        var leftProvenance = left.Provenance;
        var rightProvenance = right.Provenance;
        var byHash = CompareHash(leftProvenance, rightProvenance);
        if (byHash != 0)
        {
            return byHash;
        }

        var byScore = CompareScores(leftProvenance, rightProvenance);
        if (byScore != 0)
        {
            return byScore;
        }

        return CompareRecency(leftProvenance, rightProvenance);
    }

    private static int CompareHash(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right) =>
        right.MatchesMovieHash.CompareTo(left.MatchesMovieHash);

    private static int CompareScores(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right)
    {
        if (left.MatchPercent.HasValue != right.MatchPercent.HasValue)
        {
            return left.MatchPercent.HasValue ? -1 : 1;
        }

        if (left.MatchPercent is { } knownLeft && right.MatchPercent is { } knownRight)
        {
            return knownRight.CompareTo(knownLeft);
        }

        return 0;
    }

    private static int CompareRecency(SubtitleDownloadProvenance left, SubtitleDownloadProvenance right) =>
        right.DownloadedAtUtc.CompareTo(left.DownloadedAtUtc);

    private sealed record RankedEntry(SubtitleTrackRankingEntry Value, int Index);
}
