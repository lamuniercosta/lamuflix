using System;
using System.Linq;
using System.Threading;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowComposerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Compose_SeriesFirst_UpdatesSeenButDoesNotConsumeCadence()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(1), Item(2), Item(3)),
            BecauseYouLiked = [Because(101, "Seed A", Item(1), Item(4), Item(5), Item(6))],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(7), Item(8), Item(9)),
            RomcomsLoved = Cand(RecommendationRowKind.RomcomsLoved, null, Item(10, watched: true), Item(11, watched: true), Item(12, watched: true)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["series", "becauseYouLiked:101", "recent", "romcomsLoved"]);
        ItemIds(rows[1]).ShouldBe([4, 5, 6, 1]);
    }

    [Fact]
    public void Compose_PickTemplateExactOrder_AlternatingTailAfterHighlyRated()
    {
        // arrange
        var because = new[]
        {
            Because(106, "Seed F", Item(61), Item(62), Item(63)),
            Because(101, "Seed A", Item(11), Item(12), Item(13)),
            Because(104, "Seed D", Item(41), Item(42), Item(43)),
            Because(102, "Seed B", Item(21), Item(22), Item(23)),
            Because(105, "Seed E", Item(51), Item(52), Item(53)),
            Because(103, "Seed C", Item(31), Item(32), Item(33)),
        };
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked = because,
            Recent = Cand(RecommendationRowKind.Recent, null, Item(71), Item(72), Item(73)),
            Short = Cand(RecommendationRowKind.Short, null, Item(81), Item(82), Item(83)),
            HighlyRated = Cand(RecommendationRowKind.HighlyRated, null, Item(91), Item(92), Item(93)),
            GenreToWatch =
            [
                Cand(RecommendationRowKind.GenreToWatch, Subject(12, "G12"), Item(114), Item(115), Item(116)),
                Cand(RecommendationRowKind.GenreToWatch, Subject(10, "G10"), Item(101), Item(102), Item(103)),
                Cand(RecommendationRowKind.GenreToWatch, Subject(13, "G13"), Item(121), Item(122), Item(123)),
                Cand(RecommendationRowKind.GenreToWatch, Subject(11, "G11"), Item(111), Item(112), Item(113)),
            ],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(
        [
            "becauseYouLiked:101", "recent", "becauseYouLiked:102", "genreToWatch:10",
            "becauseYouLiked:103", "short", "becauseYouLiked:104", "genreToWatch:11",
            "highlyRated", "becauseYouLiked:105", "genreToWatch:12", "becauseYouLiked:106", "genreToWatch:13",
        ]);
    }

    [Fact]
    public void Compose_RewatchTemplateExactOrder_TailRoundRobinEstablishedBeforeDrain()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            RomcomsLoved = Cand(RecommendationRowKind.RomcomsLoved, null, Item(201, watched: true), Item(202, watched: true), Item(203, watched: true)),
            Director =
            [
                Cand(RecommendationRowKind.Director, Subject(102, "Beth"), Item(215, watched: true), Item(216, watched: true), Item(217, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(101, "Adam"), Item(211, watched: true), Item(212, watched: true), Item(213, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(103, "Carl"), Item(221, watched: true), Item(222, watched: true), Item(223, watched: true)),
            ],
            GenreLoved =
            [
                Cand(RecommendationRowKind.GenreLoved, Subject(22, "G22"), Item(244, watched: true), Item(245, watched: true), Item(246, watched: true)),
                Cand(RecommendationRowKind.GenreLoved, Subject(20, "G20"), Item(231, watched: true), Item(232, watched: true), Item(233, watched: true)),
                Cand(RecommendationRowKind.GenreLoved, Subject(21, "G21"), Item(241, watched: true), Item(242, watched: true), Item(243, watched: true)),
            ],
            Actor =
            [
                Cand(RecommendationRowKind.Actor, Subject(302, "Yara"), Item(255, watched: true), Item(256, watched: true), Item(257, watched: true)),
                Cand(RecommendationRowKind.Actor, Subject(301, "Xena"), Item(251, watched: true), Item(252, watched: true), Item(253, watched: true)),
            ],
            BecauseYouLiked =
            [
                Because(203, "Seed C", Item(274, watched: true), Item(275, watched: true), Item(276, watched: true)),
                Because(201, "Seed A", Item(261, watched: true), Item(262, watched: true), Item(263, watched: true)),
                Because(202, "Seed B", Item(271, watched: true), Item(272, watched: true), Item(273, watched: true)),
            ],
            HighestRated = Cand(RecommendationRowKind.HighestRated, null, Item(281, watched: true), Item(282, watched: true), Item(283, watched: true)),
            DecadeLoved =
            [
                Cand(RecommendationRowKind.DecadeLoved, Subject(1990, "1990"), Item(292, watched: true, liked: true), Item(293, watched: true, liked: true), Item(294, watched: true, liked: true)),
                Cand(RecommendationRowKind.DecadeLoved, Subject(1980, "1980"), Item(291, watched: true, liked: true), Item(295, watched: true, liked: true), Item(296, watched: true, liked: true)),
            ],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(
        [
            "romcomsLoved", "director:101", "genreLoved:20", "actor:301", "becauseYouLiked:201",
            "director:102", "genreLoved:21", "actor:302", "highestRated", "becauseYouLiked:202",
            "genreLoved:22", "director:103", "becauseYouLiked:203", "decadeLoved:1980", "decadeLoved:1990",
        ]);
    }

    [Fact]
    public void Compose_CadenceAfterTwoPlacedPicks_SkippedRewatchDoesNotConsumeSlot()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked = [Because(101, "Seed A", Item(1), Item(2), Item(3))],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(4), Item(5), Item(6)),
            RomcomsLoved = Cand(RecommendationRowKind.RomcomsLoved, null, Item(1), Item(2), Item(3)),
            Director = [Cand(RecommendationRowKind.Director, Subject(101, "Adam"), Item(7, watched: true), Item(8, watched: true), Item(9, watched: true))],
            GenreLoved = [Cand(RecommendationRowKind.GenreLoved, Subject(20, "G20"), Item(10, watched: true), Item(11, watched: true), Item(12, watched: true))],
            Short = Cand(RecommendationRowKind.Short, null, Item(13), Item(14), Item(15)),
            GenreToWatch = [Cand(RecommendationRowKind.GenreToWatch, Subject(10, "G10"), Item(16), Item(17), Item(18))],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(
            ["becauseYouLiked:101", "recent", "director:101", "genreToWatch:10", "short", "genreLoved:20"]);
    }

    [Fact]
    public void Compose_DroppedPickDoesNotConsumeCadence()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked =
            [
                Because(101, "Seed A", Item(1), Item(2), Item(3)),
                Because(102, "Seed B", Item(4), Item(5), Item(6)),
            ],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2), Item(7)),
            RomcomsLoved = Cand(RecommendationRowKind.RomcomsLoved, null, Item(8, watched: true), Item(9, watched: true), Item(10, watched: true)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["becauseYouLiked:101", "becauseYouLiked:102", "romcomsLoved"]);
    }

    [Fact]
    public void Compose_FewerThanThreeDistinctNew_DuplicatesCannotCountTwiceAndRowDroppedWhole()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(10), Item(11), Item(12)),
            BecauseYouLiked = [Because(101, "Seed A", Item(10), Item(1), Item(1), Item(2))],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2), Item(3)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["series", "recent"]);
        ItemIds(rows[1]).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Compose_NewBeforeRepeated_CutToTen_TruncatedFilmsDoNotJoinSeen()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(1), Item(2), Item(3)),
            BecauseYouLiked =
            [
                Because(101, "Seed A", Item(50), Item(51), Item(52), Item(53), Item(54)),
                Because(102, "Seed B", Item(20), Item(1), Item(21), Item(22)),
            ],
            Recent = Cand(
                RecommendationRowKind.Recent,
                null,
                Item(10), Item(1), Item(10), Item(11), Item(12), Item(13), Item(14), Item(15), Item(16), Item(17), Item(18), Item(19), Item(20)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["series", "becauseYouLiked:101", "recent", "becauseYouLiked:102"]);
        ItemIds(rows[2]).ShouldBe([10, 11, 12, 13, 14, 15, 16, 17, 18, 19]);
        ItemIds(rows[3]).ShouldBe([20, 21, 22, 1]);
    }

    [Fact]
    public void Compose_DroppedRowFilmsDoNotJoinSeen()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(10), Item(11), Item(12)),
            BecauseYouLiked = [Because(101, "Seed A", Item(10), Item(1), Item(2))],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2), Item(3), Item(4)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["series", "recent"]);
        ItemIds(rows[1]).ShouldBe([1, 2, 3, 4]);
    }

    [Fact]
    public void Compose_BecauseRewatch_AllWatchedEmittedTrue_MixedEmittedFalse()
    {
        // arrange
        var allWatched = new RecommendationRowFeedInput
        {
            BecauseYouLiked = [Because(101, "Seed A", Item(1, watched: true), Item(2, watched: true), Item(3, watched: true))],
        };
        var mixed = new RecommendationRowFeedInput
        {
            BecauseYouLiked =
            [
                Because(
                    101,
                    "Seed A",
                    Item(1),
                    Item(2, watched: true),
                    Item(3, watched: true),
                    Item(4, watched: true)),
            ],
        };

        // act
        var allRows = RecommendationRowComposer.Compose(allWatched, CancellationToken.None);
        var mixedRows = RecommendationRowComposer.Compose(mixed, CancellationToken.None);

        // assert
        allRows[0].Rewatch.ShouldBeTrue();
        mixedRows[0].Rewatch.ShouldBeFalse();
    }

    [Fact]
    public void Compose_DirectorActorRewatch_StrictMajorityWatchedEmitted()
    {
        // arrange
        var majority = new RecommendationRowFeedInput
        {
            Director =
            [
                Cand(
                    RecommendationRowKind.Director,
                    Subject(101, "Adam"),
                    Item(1),
                    Item(2, watched: true),
                    Item(3, watched: true),
                    Item(4, watched: true)),
            ],
            Actor =
            [
                Cand(
                    RecommendationRowKind.Actor,
                    Subject(301, "Xena"),
                    Item(11, watched: true),
                    Item(12, watched: true),
                    Item(13),
                    Item(14)),
            ],
        };

        // act
        var rows = RecommendationRowComposer.Compose(majority, CancellationToken.None);

        // assert
        rows.Single(row => row.Kind == RecommendationRowKind.Director).Rewatch.ShouldBeTrue();
        rows.Single(row => row.Kind == RecommendationRowKind.Actor).Rewatch.ShouldBeFalse();
    }

    [Fact]
    public void Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(1, watched: true), Item(2, watched: true), Item(3, watched: true)),
            Recent = Cand(RecommendationRowKind.Recent, null, Item(11, watched: true), Item(12, watched: true), Item(13, watched: true)),
            Short = Cand(RecommendationRowKind.Short, null, Item(21, watched: true), Item(22, watched: true), Item(23, watched: true)),
            GenreToWatch = [Cand(RecommendationRowKind.GenreToWatch, Subject(10, "G10"), Item(31, watched: true), Item(32, watched: true), Item(33, watched: true))],
            HighlyRated = Cand(RecommendationRowKind.HighlyRated, null, Item(41, watched: true), Item(42, watched: true), Item(43, watched: true)),
            RomcomsLoved = Cand(RecommendationRowKind.RomcomsLoved, null, Item(51), Item(52), Item(53)),
            GenreLoved = [Cand(RecommendationRowKind.GenreLoved, Subject(20, "G20"), Item(61), Item(62), Item(63))],
            HighestRated = Cand(RecommendationRowKind.HighestRated, null, Item(71), Item(72), Item(73)),
            DecadeLoved = [Cand(RecommendationRowKind.DecadeLoved, Subject(1990, "1990"), Item(81), Item(82), Item(83))],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        foreach (var row in rows.Where(row => row.Kind.Name is "romcomsLoved" or "genreLoved" or "highestRated" or "decadeLoved"))
        {
            row.Rewatch.ShouldBeTrue();
        }

        foreach (var row in rows.Where(row => row.Kind.Name is "series" or "recent" or "short" or "genreToWatch" or "highlyRated"))
        {
            row.Rewatch.ShouldBeFalse();
        }
    }

    [Fact]
    public void OrderAndRoute_BecauseOrdering_UnwatchedCountTopScoreHitCountTitleThenSeedId()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked =
            [
                Because(105, "Same", Item(51, score: 0.5), Item(52, watched: true, score: 0.4)),
                Because(103, "Same", Item(31, score: 0.9), Item(32, watched: true, score: 0.8)),
                Because(101, "Alpha", Item(11, score: 0.9), Item(12, watched: true, score: 0.8)),
                Because(102, "Beta", Item(21, score: 0.1), Item(22, score: 0.1), Item(23, watched: true, score: 0.1), Item(24, watched: true, score: 0.1)),
                Because(104, "Alpha", Item(41, score: 0.9), Item(42, watched: true, score: 0.8)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.BecausePicks.Select(SubjectId).ShouldBe([102, 101, 104, 103, 105]);
    }

    [Fact]
    public void OrderAndRoute_GenreAndPersonOrdering_LikedCountsThenDeterministicTieBreaks()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, liked: true), Entry(2, liked: true), Entry(3), Entry(4),
            Entry(5, liked: true), Entry(6, liked: true), Entry(7, liked: true),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")], directors: [Facet(100, "Zed")], actors: [Facet(300, "Yara")]),
            Identities(2, genres: [Facet(10, "Drama")], directors: [Facet(100, "Zed")], actors: [Facet(300, "Yara")]),
            Identities(3, genres: [Facet(20, "Comedy")], directors: [Facet(100, "Zed")], actors: [Facet(301, "Xena")]),
            Identities(4, genres: [Facet(20, "Comedy")], directors: [Facet(101, "Adam")], actors: [Facet(301, "Xena")]),
            Identities(5, genres: [Facet(30, "Horror")], directors: [Facet(101, "Adam")], actors: [Facet(302, "Xena")]),
            Identities(6, genres: [Facet(30, "Horror")], directors: [Facet(102, "Adam")], actors: [Facet(302, "Xena")]),
            Identities(7, directors: [Facet(101, "Adam")]),
        };
        var input = new RecommendationRowFeedInput
        {
            Entries = entries,
            Identities = identities,
            GenreToWatch =
            [
                Cand(RecommendationRowKind.GenreToWatch, Subject(30, "Horror"), Item(31), Item(32), Item(33)),
                Cand(RecommendationRowKind.GenreToWatch, Subject(10, "Drama"), Item(11), Item(12), Item(13)),
                Cand(RecommendationRowKind.GenreToWatch, Subject(20, "Comedy"), Item(21), Item(22), Item(23)),
            ],
            GenreLoved =
            [
                Cand(RecommendationRowKind.GenreLoved, Subject(21, "G21"), Item(211, watched: true), Item(212, watched: true), Item(213, watched: true)),
                Cand(RecommendationRowKind.GenreLoved, Subject(20, "G20"), Item(201, watched: true), Item(202, watched: true), Item(203, watched: true), Item(204, watched: true)),
                Cand(RecommendationRowKind.GenreLoved, Subject(22, "G22"), Item(221, watched: true), Item(222, watched: true), Item(223, watched: true)),
            ],
            Director =
            [
                Cand(RecommendationRowKind.Director, Subject(102, "Adam"), Item(121, watched: true), Item(122, watched: true), Item(123, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(100, "Zed"), Item(101, watched: true), Item(102, watched: true), Item(103, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(101, "Adam"), Item(111, watched: true), Item(112, watched: true), Item(113, watched: true)),
            ],
            Actor =
            [
                Cand(RecommendationRowKind.Actor, Subject(302, "Xena"), Item(131, watched: true), Item(132, watched: true), Item(133, watched: true)),
                Cand(RecommendationRowKind.Actor, Subject(301, "Xena"), Item(141, watched: true), Item(142, watched: true), Item(143, watched: true)),
                Cand(RecommendationRowKind.Actor, Subject(300, "Yara"), Item(151, watched: true), Item(152, watched: true), Item(153, watched: true)),
            ],
            DecadeLoved =
            [
                Cand(RecommendationRowKind.DecadeLoved, Subject(1990, "1990"), Item(161, liked: true), Item(162, liked: true), Item(163, liked: true)),
                Cand(RecommendationRowKind.DecadeLoved, Subject(1980, "1980"), Item(171, liked: true), Item(172, liked: true), Item(173, liked: true), Item(174, liked: true)),
                Cand(RecommendationRowKind.DecadeLoved, Subject(1970, "1970"), Item(181, liked: true), Item(182, liked: true), Item(183, liked: true)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.GenreToWatch.Select(SubjectId).ShouldBe([10, 30, 20]);
        streams.GenreLoved.Select(SubjectId).ShouldBe([20, 21, 22]);
        streams.Director.Select(SubjectId).ShouldBe([101, 100, 102]);
        streams.Actor.Select(SubjectId).ShouldBe([302, 300, 301]);
        streams.DecadeLoved.Select(SubjectId).ShouldBe([1980, 1970, 1990]);
    }

    [Fact]
    public void OrderAndRoute_BecauseRouting_FullPoolOneUnwatchedToPicksAllWatchedToRewatch()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked =
            [
                Because(101, "Mixed", Item(1), Item(2, watched: true), Item(3, watched: true)),
                Because(102, "OneUnwatched", Item(4), Item(5, watched: true), Item(6, watched: true)),
                Because(103, "AllWatched", Item(7, watched: true), Item(8, watched: true), Item(9, watched: true)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.BecausePicks.Select(SubjectId).ShouldContain(102);
        streams.BecausePicks.Select(SubjectId).ShouldNotContain(103);
        streams.BecauseRewatch.Select(SubjectId).ShouldBe([103]);
    }

    [Fact]
    public void Compose_EvidenceStaysNullOnElevenNonSimilarityKindsAfterSlice_BecauseKeepsEvidence()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Series = Cand(RecommendationRowKind.Series, null, Item(1, evidence: "leak"), Item(2, evidence: "leak"), Item(3, evidence: "leak")),
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1, evidence: "leak"), Item(4, evidence: "leak"), Item(5, evidence: "leak"), Item(6, evidence: "leak")),
            BecauseYouLiked =
            [
                Because(101, "Seed A", Item(7, evidence: "Same director: A", score: 0.9), Item(8, score: 0.8), Item(9, score: 0.7)),
            ],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        foreach (var row in rows.Where(row => !row.Kind.Equals(RecommendationRowKind.BecauseYouLiked)))
        {
            row.Items.All(item => item.Evidence is null).ShouldBeTrue();
        }

        var because = rows.Single(row => row.Kind.Equals(RecommendationRowKind.BecauseYouLiked));
        because.Items[0].Evidence.ShouldBe("Same director: A");
        because.Items[1].Evidence.ShouldBeNull();
    }

    [Fact]
    public void Compose_RepeatComposition_IdenticalRowsAndKeys()
    {
        // arrange
        RecommendationRowFeedInput Build() => new()
        {
            BecauseYouLiked =
            [
                Because(102, "Seed B", Item(4), Item(5), Item(6)),
                Because(101, "Seed A", Item(1), Item(2), Item(3)),
            ],
            Recent = Cand(RecommendationRowKind.Recent, null, Item(7), Item(8), Item(9)),
        };

        // act
        var first = RecommendationRowComposer.Compose(Build(), CancellationToken.None);
        var second = RecommendationRowComposer.Compose(Build(), CancellationToken.None);

        // assert
        first.Select(row => row.Key).ShouldBe([.. second.Select(row => row.Key)]);
        first.Zip(second).ShouldAllBe(pair => ItemIds(pair.First).SequenceEqual(ItemIds(pair.Second)) && pair.First.Rewatch == pair.Second.Rewatch);
    }

    [Fact]
    public void Compose_CancelledToken_ThrowsAndReturnsNoPartialFeed()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2), Item(3)),
        };
        using var source = new CancellationTokenSource();
        source.Cancel();

        // act / assert
        Should.Throw<OperationCanceledException>(() => RecommendationRowComposer.Compose(input, source.Token));
    }

    [Fact]
    public void Compose_EmptyAndInsufficientInputs_ProduceEmptyFeed()
    {
        // arrange
        var empty = new RecommendationRowFeedInput();
        var insufficient = new RecommendationRowFeedInput
        {
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2)),
            Short = Cand(RecommendationRowKind.Short, null, Item(1), Item(2)),
        };

        // act / assert
        RecommendationRowComposer.Compose(empty, CancellationToken.None).ShouldBeEmpty();
        RecommendationRowComposer.Compose(insufficient, CancellationToken.None).ShouldBeEmpty();
    }

    [Fact]
    public void Compose_NoLikedSeedCandidates_SeedlessRecentStillEmits()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Recent = Cand(RecommendationRowKind.Recent, null, Item(1), Item(2), Item(3)),
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["recent"]);
    }

    [Fact]
    public void Compose_SeededButNothingQualifies_EmptyFeed()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked = [Because(101, "Seed A", Item(1), Item(2))],
            GenreLoved = [Cand(RecommendationRowKind.GenreLoved, Subject(20, "G20"), Item(3, watched: true), Item(4, watched: true))],
        };

        // act / assert
        RecommendationRowComposer.Compose(input, CancellationToken.None).ShouldBeEmpty();
    }

    private static int SubjectId(RecommendationCandidateRow row) => row.Subject is { } subject ? subject.Id : -1;

    private static int[] ItemIds(RecommendationComposedRow row) =>
        [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static RecommendationRowSubject Subject(int id, string name) => new(id, name);

    private static RecommendationRowItem Item(
        int id,
        bool watched = false,
        bool liked = false,
        double? score = null,
        string? evidence = null,
        Review? review = null) =>
        new(
            new MovieSummary(
                new MovieId(id),
                $"Film {id}",
                null,
                2000,
                100,
                8.0m,
                EnrichmentStatus.Enriched,
                false,
                watched,
                review ?? (liked ? Review.Liked : Review.None)),
            evidence,
            score);

    private static RecommendationCandidateRow Cand(
        RecommendationRowKind kind,
        RecommendationRowSubject? subject,
        params RecommendationRowItem[] items) =>
        new(kind, subject, null, items);

    private static RecommendationCandidateRow Because(
        int seedId,
        string title,
        params RecommendationRowItem[] items) =>
        new(
            RecommendationRowKind.BecauseYouLiked,
            new RecommendationRowSubject(seedId, title),
            null,
            [.. items.Select(item => item with { Score = item.Score ?? 0.5 })]);

    private static RecommendationLibraryEntry Entry(int id, bool liked = false) =>
        new(
            new MovieFeatures(releaseYear: new ReleaseYear(2000, Now)),
            new MovieSummary(
                new MovieId(id),
                $"Film {id}",
                null,
                2000,
                100,
                8.0m,
                EnrichmentStatus.Enriched,
                false,
                false,
                liked ? Review.Liked : Review.None));

    private static RecommendationEntityIdentity Facet(int id, string name) => new(id, name);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        RecommendationEntityIdentity[]? genres = null,
        RecommendationEntityIdentity[]? directors = null,
        RecommendationEntityIdentity[]? actors = null) =>
        new(
            new MovieId(movieId),
            genres ?? [],
            directors ?? [],
            actors ?? []);
}
