using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleTrackRankingPropertyTests
{
    private static readonly string[] Languages = ["en", "es", "und", "fr"];
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly MovieId Movie = new(42);

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_NeverDropsOrDuplicatesTracks(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        var ids = ranked.Select(track => track.Id).ToArray();
        return ids.Length == entries.Count
            && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length
            && entries.All(entry => ids.Contains(entry.Track.Id, StringComparer.Ordinal));
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_AlwaysPartitionsLanguagesByFirstAppearance(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var languages = SubtitleTrackRanking.Rank(entries).Select(track => track.Language).ToArray();

        // assert
        var expected = entries.Select(entry => entry.Track.Language).Distinct(StringComparer.Ordinal).ToArray();
        var actual = new List<string>();
        foreach (var language in languages)
        {
            if (actual.Count == 0 || !string.Equals(actual[^1], language, StringComparison.Ordinal))
            {
                actual.Add(language);
            }
        }

        return actual.SequenceEqual(expected, StringComparer.Ordinal);
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_NeverPlacesUnrecordedBeforeRecordedInTheSameLanguage(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        var seenUnrecorded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var track in ranked)
        {
            if (IsRecorded(track, entries))
            {
                if (seenUnrecorded.Contains(track.Language))
                {
                    return false;
                }
            }
            else
            {
                seenUnrecorded.Add(track.Language);
            }
        }

        return true;
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_NeverPlacesMissingScoreBeforeKnownScoreAtTheSameHashRank(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var ranked = SubtitleTrackRanking.Rank(entries).ToArray();

        // assert
        for (var index = 1; index < ranked.Length; index++)
        {
            var previous = ProvenanceOf(ranked[index - 1], entries);
            var current = ProvenanceOf(ranked[index], entries);
            if (previous is not null && current is not null
                && ranked[index - 1].Language == ranked[index].Language
                && previous.MatchesMovieHash == current.MatchesMovieHash
                && previous.MatchPercent is null && current.MatchPercent is not null)
            {
                return false;
            }
        }

        return true;
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_KnownScoresDescendAtTheSameHashRank(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var ranked = SubtitleTrackRanking.Rank(entries).ToArray();

        // assert
        for (var index = 1; index < ranked.Length; index++)
        {
            var previous = ProvenanceOf(ranked[index - 1], entries);
            var current = ProvenanceOf(ranked[index], entries);
            if (previous?.MatchPercent is not null && current?.MatchPercent is not null
                && ranked[index - 1].Language == ranked[index].Language
                && previous.MatchesMovieHash == current.MatchesMovieHash
                && previous.MatchPercent < current.MatchPercent)
            {
                return false;
            }
        }

        return true;
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_DownloadTimeDescendsForEqualScoresAndHash(int seed, int countSeed)
    {
        // arrange
        var entries = Compose(seed, countSeed);

        // act
        var ranked = SubtitleTrackRanking.Rank(entries).ToArray();

        // assert
        for (var index = 1; index < ranked.Length; index++)
        {
            var previous = ProvenanceOf(ranked[index - 1], entries);
            var current = ProvenanceOf(ranked[index], entries);
            if (previous is not null && current is not null
                && ranked[index - 1].Language == ranked[index].Language
                && previous.MatchesMovieHash == current.MatchesMovieHash
                && previous.MatchPercent == current.MatchPercent
                && previous.DownloadedAtUtc < current.DownloadedAtUtc)
            {
                return false;
            }
        }

        return true;
    }

    [Property(MaxTest = 200)]
    [Trait("Category", "Property")]
    public bool Rank_ExactTiesKeepDiscoveryOrder(int seed, int countSeed)
    {
        // arrange
        var tied = Compose(seed, countSeed)
            .Select((entry, index) => new SubtitleTrackRankingEntry(
                entry.Track,
                Record($"release-{index}", $"provider-{index}", "stored", hash: true, score: 80, day: 3)))
            .ToArray();

        // act
        var ranked = SubtitleTrackRanking.Rank(tied);

        // assert
        var lastIndexByLanguage = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var track in ranked)
        {
            var index = Array.FindIndex(tied, entry => entry.Track.Id == track.Id);
            if (lastIndexByLanguage.TryGetValue(track.Language, out var last) && index < last)
            {
                return false;
            }

            lastIndexByLanguage[track.Language] = index;
        }

        return true;
    }

    private static bool IsRecorded(SubtitleTrack track, IReadOnlyList<SubtitleTrackRankingEntry> entries) =>
        entries.Any(entry => entry.Track.Id == track.Id && entry.Provenance is not null);

    private static SubtitleDownloadProvenance? ProvenanceOf(
        SubtitleTrack track,
        IReadOnlyList<SubtitleTrackRankingEntry> entries) =>
        entries.FirstOrDefault(entry => entry.Track.Id == track.Id)?.Provenance;

    private static List<SubtitleTrackRankingEntry> Compose(int seed, int countSeed)
    {
        var count = (countSeed & int.MaxValue) % 17;
        var state = (uint)(seed | 1);
        var entries = new List<SubtitleTrackRankingEntry>(count);
        for (var index = 0; index < count; index++)
        {
            state = Next(state);
            var language = Languages[state % Languages.Length];
            state = Next(state);
            var recorded = state % 3 != 0;
            state = Next(state);
            var hash = state % 2 == 0;
            state = Next(state);
            int? score = state % 4 == 0 ? null : (int)(state % 101);
            state = Next(state);
            var day = (int)(state % 10);
            var track = new SubtitleTrack($"id-{index}", $"label-{index}", language, IsDefault: false);
            var provenance = recorded
                ? Record($"release-{index}", $"provider-{index}", "stored", hash, score, day)
                : null;
            entries.Add(new SubtitleTrackRankingEntry(track, provenance));
        }

        return entries;
    }

    private static SubtitleDownloadProvenance Record(
        string release,
        string provider,
        string language,
        bool hash,
        int? score,
        int day) =>
        new(
            Movie,
            "Subs/Film-en.srt",
            provider,
            release,
            language,
            hash,
            score,
            Start.AddDays(day));

    private static uint Next(uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }
}
