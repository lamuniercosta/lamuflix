using System;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleTrackRankingTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly MovieId Movie = new(42);

    [Fact]
    public void Rank_WithinLanguage_PutsRecordedTracksBeforeUnrecorded()
    {
        // arrange
        var entries = new[]
        {
            Unrecorded("un", "en"),
            Recorded("recorded", "en", hash: false, score: 10, day: 0),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["recorded", "un"]);
    }

    [Fact]
    public void Rank_WithinLanguage_HashMatchPrecedesNonHashRegardlessOfScore()
    {
        // arrange
        var entries = new[]
        {
            Recorded("no-hash", "en", hash: false, score: 100, day: 1),
            Recorded("hash", "en", hash: true, score: 1, day: 0),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["hash", "no-hash"]);
    }

    [Fact]
    public void Rank_WithinLanguage_KnownScoreDescendsAndMissingScoreFollowsKnownAtSameHashRank()
    {
        // arrange
        var entries = new[]
        {
            Recorded("missing", "en", hash: false, score: null, day: 9),
            Recorded("low", "en", hash: false, score: 40, day: 8),
            Recorded("high", "en", hash: false, score: 90, day: 7),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["high", "low", "missing"]);
    }

    [Fact]
    public void Rank_WithinLanguage_DownloadTimeDescendsAfterEqualEvidence()
    {
        // arrange
        var entries = new[]
        {
            Recorded("older", "en", hash: true, score: 90, day: 1),
            Recorded("newer", "en", hash: true, score: 90, day: 5),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["newer", "older"]);
    }

    [Fact]
    public void Rank_WithinLanguage_ExactTiesKeepDiscoveryOrder()
    {
        // arrange
        var entries = new[]
        {
            Recorded("first", "en", hash: true, score: 90, day: 3),
            Recorded("second", "en", hash: true, score: 90, day: 3),
            Recorded("third", "en", hash: true, score: 90, day: 3),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["first", "second", "third"]);
    }

    [Fact]
    public void Rank_WithinLanguage_UnrecordedTracksKeepDiscoveryOrder()
    {
        // arrange
        var entries = new[]
        {
            Unrecorded("first", "en"),
            Unrecorded("second", "en"),
            Unrecorded("third", "en"),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["first", "second", "third"]);
    }

    [Fact]
    public void Rank_AcrossLanguages_PartitionsFollowFirstDiscoveryAppearance()
    {
        // arrange
        var entries = new[]
        {
            Unrecorded("es-first", "es"),
            Unrecorded("en-first", "en"),
            Unrecorded("es-second", "es"),
            Unrecorded("fr-first", "fr"),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        ranked.Select(track => track.Id).ShouldBe(["es-first", "es-second", "en-first", "fr-first"]);
        ranked.Select(track => track.Language).ShouldBe(["es", "es", "en", "fr"]);
    }

    [Fact]
    public void Rank_RankingEvidenceNeverChangesDiscoveryLabelOrLanguage()
    {
        // arrange
        var entries = new[]
        {
            new SubtitleTrackRankingEntry(
                new SubtitleTrack("id", "English", "en", IsDefault: true),
                Record("release", "provider", "es", hash: true, score: 90, day: 1)),
        };

        // act
        var ranked = SubtitleTrackRanking.Rank(entries);

        // assert
        var track = ranked.ShouldHaveSingleItem();
        track.Label.ShouldBe("English");
        track.Language.ShouldBe("en");
        track.IsDefault.ShouldBeTrue();
        track.ReleaseName.ShouldBe("release");
        track.Provider.ShouldBe("provider");
    }

    [Fact]
    public void Rank_EmptyInput_ReturnsEmptyResult()
    {
        // act
        var ranked = SubtitleTrackRanking.Rank([]);

        // assert
        ranked.ShouldBeEmpty();
    }

    [Fact]
    public void Rank_NullInput_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => SubtitleTrackRanking.Rank(null!);

        // assert
        Should.Throw<ArgumentNullException>(act).ParamName.ShouldBe("entries");
    }

    private static SubtitleTrackRankingEntry Unrecorded(string id, string language) =>
        new(new SubtitleTrack(id, $"label-{id}", language, IsDefault: false), null);

    private static SubtitleTrackRankingEntry Recorded(
        string id,
        string language,
        bool hash,
        int? score,
        int day) =>
        new(
            new SubtitleTrack(id, $"label-{id}", language, IsDefault: false),
            Record($"release-{id}", $"provider-{id}", "stored-language", hash, score, day));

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
}
