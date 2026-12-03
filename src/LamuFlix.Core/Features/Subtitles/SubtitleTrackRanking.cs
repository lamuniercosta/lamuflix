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
        if (left.Provenance is null || right.Provenance is null)
        {
            return left.Provenance is null ? (right.Provenance is null ? 0 : 1) : -1;
        }

        var byHash = right.Provenance.MatchesMovieHash.CompareTo(left.Provenance.MatchesMovieHash);
        if (byHash != 0)
        {
            return byHash;
        }

        var leftScore = left.Provenance.MatchPercent;
        var rightScore = right.Provenance.MatchPercent;
        if (leftScore.HasValue != rightScore.HasValue)
        {
            return leftScore.HasValue ? -1 : 1;
        }

        if (leftScore is { } knownLeft && rightScore is { } knownRight && knownLeft != knownRight)
        {
            return knownRight.CompareTo(knownLeft);
        }

        return right.Provenance.DownloadedAtUtc.CompareTo(left.Provenance.DownloadedAtUtc);
    }

    private sealed record RankedEntry(SubtitleTrackRankingEntry Value, int Index);
}
