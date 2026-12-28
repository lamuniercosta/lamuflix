using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using Contribution = LamuFlix.Core.Features.Recommendations.OutsideLibraryRecommendationContribution;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryRankingPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool RankAll_DuplicatePairsAndShuffledInput_ProduceIdenticalCards(
        int[] sourceSeeds,
        int[] tmdbSeeds,
        int shuffleSeed)
    {
        // arrange
        var contributions = BuildContributions(sourceSeeds, tmdbSeeds)
            .SelectMany(contribution => new[] { contribution, contribution })
            .ToArray();
        var shuffled = contributions
            .OrderBy(contribution => (contribution.SourceMovieId.Value * 397) ^ contribution.TmdbId ^ shuffleSeed)
            .ThenBy(contribution => contribution.SeedTitle, StringComparer.Ordinal)
            .ToArray();

        // act
        var original = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options())
            .OrderBy(candidate => candidate.TmdbId)
            .Select(Describe)
            .ToArray();
        var reordered = OutsideLibraryRanking.RankAll(Snapshot(shuffled), Options())
            .OrderBy(candidate => candidate.TmdbId)
            .Select(Describe)
            .ToArray();

        // assert
        return original.SequenceEqual(reordered);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Rank_AlwaysSortedByScoreThenTmdbIdAndBoundedAtTwenty(
        int[] sourceSeeds,
        int[] tmdbSeeds)
    {
        // arrange
        var contributions = BuildContributions(sourceSeeds, tmdbSeeds).ToArray();
        var rankedCandidates = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // act
        var cards = OutsideLibraryRanking.Rank(Snapshot(contributions), Options());

        // assert
        var expected = rankedCandidates
            .OrderByDescending(candidate => candidate.SeedCount >= 2)
            .ThenByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.TmdbId)
            .Take(20)
            .Select(candidate => candidate.Card);
        return cards.Count <= 20 && cards.SequenceEqual(expected);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool RankAll_MixedSources_AreShuffleInvariantAndCollisionSafe(
        int[] sourceSeeds,
        int[] markedSeeds,
        int[] candidateSeeds,
        int shuffleSeed)
    {
        // arrange
        var librarySources = sourceSeeds.Select(value => (int)(Math.Abs((long)value) % 4) + 1).Distinct().Take(4).ToArray();
        var markedIds = markedSeeds.Select(value => (int)(Math.Abs((long)value) % 4) + 700).Distinct().Take(4).ToArray();
        var candidates = candidateSeeds.Select(value => (int)(Math.Abs((long)value) % 6) + 900).Distinct().Take(6).ToArray();
        Contribution[] contributions =
        [
            .. librarySources.SelectMany(source => candidates.Select(candidate => Contribution(
                source,
                candidate,
                liked: true))),
            .. markedIds.SelectMany(marked => candidates.Select(candidate => Marked(
                marked,
                candidate,
                marked % 2 == 0 ? OutsideLibraryChoice.Liked : OutsideLibraryChoice.Watched,
                $"Marked {marked}"))),
        ];
        Contribution[] duplicated = [.. contributions, .. contributions];
        var shuffled = duplicated
            .OrderBy(contribution => (contribution.SourceMovieId.Value * 397) ^ contribution.TmdbId ^ shuffleSeed)
            .ThenBy(contribution => contribution.SeedTitle, StringComparer.Ordinal)
            .ToArray();

        // act
        var original = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options())
            .OrderBy(candidate => candidate.TmdbId)
            .Select(Describe)
            .ToArray();
        var reordered = OutsideLibraryRanking.RankAll(Snapshot(shuffled), Options())
            .OrderBy(candidate => candidate.TmdbId)
            .Select(Describe)
            .ToArray();

        // assert
        return original.SequenceEqual(reordered);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool OutsideLibraryLibraryIndex_MatchesPreviousScan(
        int[] librarySeeds,
        int[] candidateSeeds)
    {
        // arrange
        var library = BuildLibraryIdentities(librarySeeds);
        var index = new OutsideLibraryLibraryIndex(library);
        var candidates = BuildIndexCandidates(candidateSeeds);

        // act
        var matches = candidates.Select(candidate => index.Contains(
            candidate.TmdbId,
            candidate.Title,
            candidate.Year) == PreviousScanContains(library, candidate.TmdbId, candidate.Title, candidate.Year)).ToArray();

        // assert
        return matches.All(match => match);
    }

    private static OutsideLibraryMovieIdentity[] BuildLibraryIdentities(int[] librarySeeds) =>
        [.. librarySeeds.Select(seed => new OutsideLibraryMovieIdentity(
            seed % 3 == 0 ? null : (int)((uint)seed % 30),
            Title(seed),
            seed % 4 == 0 ? null : (int)((uint)seed % 5 + 1990)))];

    private static (int TmdbId, string Title, int? Year)[] BuildIndexCandidates(int[] candidateSeeds) =>
        [.. candidateSeeds.Select(seed => (
            TmdbId: (int)((uint)seed % 30),
            Title: Title(seed),
            Year: seed % 4 == 0 ? (int?)null : (int)((uint)seed % 5 + 1990)))];

    private static bool PreviousScanContains(
        OutsideLibraryMovieIdentity[] library,
        int tmdbId,
        string title,
        int? year) =>
        library.Any(movie => movie.TmdbId == tmdbId || MatchesByTitleAndYear(movie, title, year));

    private static bool MatchesByTitleAndYear(
        OutsideLibraryMovieIdentity movie,
        string candidateTitle,
        int? candidateYear) =>
        movie.TmdbId is null
        && movie.ReleaseYear is { } movieYear
        && candidateYear is { } expectedYear
        && movieYear == expectedYear
        && string.Equals(NormalizeTitle(movie.Title), NormalizeTitle(candidateTitle), StringComparison.OrdinalIgnoreCase);

    private static string Title(int seed) => ((uint)seed % 4) switch
    {
        0 => "  Alpha   Beta ",
        1 => "alpha beta",
        2 => "Gamma\tDelta",
        _ => "gamma delta",
    };

    private static string NormalizeTitle(string? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        var composed = value.Normalize(System.Text.NormalizationForm.FormC).Trim();
        var builder = new System.Text.StringBuilder(composed.Length);
        var pendingSpace = false;
        foreach (var character in composed)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool RankAll_CurrentMarkedChoice_ControlsWeightAndReasonButNotIdentity(
        bool liked,
        int markedSeed,
        int candidateSeed)
    {
        // arrange
        var markedId = (int)(Math.Abs((long)markedSeed) % 1000) + 2000;
        var candidateId = (int)(Math.Abs((long)candidateSeed) % 1000) + 3000;
        Contribution[] contributions =
        [
            Contribution(1, candidateId, liked: true),
            Marked(markedId, candidateId, MarkedChoice(liked), "Marked Choice"),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        var candidate = ranked.ShouldHaveSingleItem();
        return candidate.TmdbId == candidateId
               && candidate.SeedCount == 2
               && candidate.Score == MarkedSeedScore(liked)
               && string.Equals(candidate.Card.Reason, "Recommended for Seed 1 and Marked Choice", StringComparison.Ordinal)
               && string.Equals(candidate.Card.Title, $"Candidate {candidateId}", StringComparison.Ordinal);
    }

    private static OutsideLibraryChoice MarkedChoice(bool liked) =>
        liked ? OutsideLibraryChoice.Liked : OutsideLibraryChoice.Watched;

    private static long MarkedSeedScore(bool liked) => liked ? 4L : 3L;

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool RankAll_NotInterestedMarkedSeeds_AreNeverAdmitted(
        int[] markedSeeds,
        int[] candidateSeeds)
    {
        // arrange
        var markedIds = markedSeeds
            .Select(value => (int)(Math.Abs((long)value) % 1000) + 2000)
            .Distinct()
            .Take(8)
            .ToArray();
        var candidates = candidateSeeds
            .Select(value => (int)(Math.Abs((long)value) % 1000) + 3000)
            .Distinct()
            .Take(8)
            .ToArray();
        Contribution[] contributions =
        [
            .. markedIds.SelectMany(marked => candidates.Select(candidate => Marked(
                marked,
                candidate,
                OutsideLibraryChoice.NotInterested,
                $"Marked {marked}"))),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        return ranked.Count == 0;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Admit_WholeListSelection_AtMostOnePerCollectionAllUncollectedPresentAndStableUnderReorder(
        int[] sourceSeeds,
        int[] tmdbSeeds,
        int shuffleSeed)
    {
        // arrange
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var contributions = BuildContributions(sourceSeeds, tmdbSeeds).ToArray();
        var snapshot = Snapshot(contributions);
        var rankedIds = OutsideLibraryRanking.Ranked(snapshot, Options())
            .Select(candidate => candidate.TmdbId)
            .ToArray();
        var evidence = rankedIds.Distinct()
            .ToDictionary(id => id, id => CompleteEvidence(CollectionFor(id), now));
        var expectedIds = ExpectedWholeListIds(rankedIds);
        var shuffled = contributions
            .OrderBy(contribution => (contribution.SourceMovieId.Value * 397) ^ contribution.TmdbId ^ shuffleSeed)
            .ThenBy(contribution => contribution.SeedTitle, StringComparer.Ordinal)
            .ToArray();

        // act
        var selected = OutsideLibraryCollectionSelection.Admit(
            snapshot,
            Options(),
            new OutsideLibraryEvidenceLookup(evidence, now));
        var reselected = OutsideLibraryCollectionSelection.Admit(
            Snapshot(shuffled),
            Options(),
            new OutsideLibraryEvidenceLookup(evidence, now));

        // assert
        return SelectionMatchesExpected(selected, expectedIds)
               && SelectionHasUniqueCollections(selected)
               && AllUncollectedSelected(selected, rankedIds)
               && ReselectionMatches(selected, reselected);
    }

    private static bool SelectionMatchesExpected(
        IReadOnlyList<OutsideLibraryRecommendation> selected,
        int[] expectedIds) =>
        selected.Select(card => card.TmdbId).SequenceEqual(expectedIds);

    private static bool SelectionHasUniqueCollections(IReadOnlyList<OutsideLibraryRecommendation> selected) =>
        selected.Select(card => card.TmdbId).Distinct().Count() == selected.Count
        && selected.GroupBy(card => CollectionFor(card.TmdbId))
            .Where(group => group.Key is { } id && id > 0)
            .All(group => group.Count() == 1);

    private static bool AllUncollectedSelected(
        IReadOnlyList<OutsideLibraryRecommendation> selected,
        int[] rankedIds) =>
        rankedIds.Where(id => CollectionFor(id) is null)
            .All(id => selected.Any(card => card.TmdbId == id));

    private static bool ReselectionMatches(
        IReadOnlyList<OutsideLibraryRecommendation> selected,
        IReadOnlyList<OutsideLibraryRecommendation> reselected) =>
        reselected.Select(card => card.TmdbId).SequenceEqual(selected.Select(card => card.TmdbId))
        && reselected.SequenceEqual(selected);

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Apply_PagesPartitionTheSortedFilteredList(
        int[] tmdbSeeds,
        int seedPick,
        int decadePick,
        int sortPick,
        int pageSizePick)
    {
        // arrange
        var ids = BuildPageIds(tmdbSeeds);
        var pinned = BuildPinnedCards(ids);
        var seedList = SeedFilter(seedPick);
        var decadeList = DecadeFilter(decadePick);
        var sort = PickSort(sortPick);
        var pageSize = (int)(Math.Abs((long)pageSizePick) % 4) + 1;

        // act
        var reference = OutsideLibraryPagePipeline.Apply(pinned, 1, 100, sort, seedList, decadeList);
        var pageCount = PageCount(reference.TotalCount, pageSize);
        var pages = Enumerable.Range(1, pageCount)
            .Select(page => OutsideLibraryPagePipeline.Apply(pinned, page, pageSize, sort, seedList, decadeList))
            .ToArray();
        var concatenated = pages.SelectMany(page => page.Items).ToArray();
        var pastEnd = OutsideLibraryPagePipeline.Apply(pinned, pageCount + 1, pageSize, sort, seedList, decadeList);

        // assert
        return ConcatenationMatchesReference(concatenated, reference)
            && PagesShareTotals(pages, reference)
            && PagesShareFacets(pages, reference)
            && PastEndIsEmpty(pastEnd, reference);
    }

    private static int[] BuildPageIds(int[] tmdbSeeds) =>
        [.. tmdbSeeds
            .Select(value => (int)(Math.Abs((long)value) % 40) + 100)
            .Distinct()
            .Take(12)];

    private static OutsideLibraryRecommendation[] BuildPinnedCards(int[] ids) =>
        [.. ids.Select((id, index) => new OutsideLibraryRecommendation(
            id,
            $"Title {id % 5}",
            id % 7 == 0 ? null : 1975 + (id % 40),
            null,
            "Recommended",
            SeedsFor(index)))];

    private static string[]? SeedFilter(int seedPick)
    {
        var seed = (Math.Abs((long)seedPick) % 4) switch
        {
            0 => null,
            1 => "movie:1",
            2 => "movie:2",
            _ => "tmdb:700",
        };
        return seed is null ? null : [seed];
    }

    private static int[]? DecadeFilter(int decadePick)
    {
        var decade = (Math.Abs((long)decadePick) % 4) switch
        {
            0 => (int?)null,
            1 => 1980,
            2 => 1990,
            _ => 2000,
        };
        return decade is null ? null : [decade.Value];
    }

    private static OutsideLibrarySort PickSort(int sortPick) =>
        (Math.Abs((long)sortPick) % 3) switch
        {
            0 => OutsideLibrarySort.Match,
            1 => OutsideLibrarySort.Title,
            _ => OutsideLibrarySort.Year,
        };

    private static int PageCount(int totalCount, int pageSize) =>
        totalCount == 0 ? 0 : (totalCount + pageSize - 1) / pageSize;

    private static bool ConcatenationMatchesReference(
        OutsideLibraryRecommendation[] concatenated,
        OutsideLibraryPageResult reference) =>
        concatenated.Select(card => card.TmdbId).SequenceEqual(reference.Items.Select(card => card.TmdbId))
        && concatenated.Select(card => card.TmdbId).Distinct().Count() == concatenated.Length;

    private static bool PagesShareTotals(OutsideLibraryPageResult[] pages, OutsideLibraryPageResult reference) =>
        pages.All(page => page.TotalCount == reference.TotalCount);

    private static bool PagesShareFacets(OutsideLibraryPageResult[] pages, OutsideLibraryPageResult reference) =>
        pages.All(page => page.Facets.Seeds.SequenceEqual(reference.Facets.Seeds))
        && pages.All(page => page.Facets.Decades.SequenceEqual(reference.Facets.Decades));

    private static bool PastEndIsEmpty(OutsideLibraryPageResult pastEnd, OutsideLibraryPageResult reference) =>
        pastEnd.Items.Count == 0
        && pastEnd.TotalCount == reference.TotalCount
        && pastEnd.Facets.Seeds.SequenceEqual(reference.Facets.Seeds)
        && pastEnd.Facets.Decades.SequenceEqual(reference.Facets.Decades);

    private static OutsideLibrarySeed[] SeedsFor(int index)
    {
        var seeds = new List<OutsideLibrarySeed>();
        if (index % 2 == 0)
        {
            seeds.Add(new OutsideLibrarySeed("movie:1", "Seed 1"));
        }

        if (index % 3 == 0)
        {
            seeds.Add(new OutsideLibrarySeed("movie:2", "Seed 2"));
        }

        if (index % 5 == 0)
        {
            seeds.Add(new OutsideLibrarySeed("tmdb:700", "Marked Choice"));
        }

        return [.. seeds];
    }

    private static int[] ExpectedWholeListIds(int[] rankedIds)
    {
        var seenCollections = new HashSet<int>();
        var expected = new List<int>();
        foreach (var id in rankedIds)
        {
            if (CollectionFor(id) is { } collection && !seenCollections.Add(collection))
            {
                continue;
            }

            expected.Add(id);
        }

        return [.. expected];
    }

    [Fact]
    public void RankAll_TwoUnmarkedSeeds_ReasonListsBothSeedTitles()
    {
        // arrange
        Contribution[] contributions =
        [
            Contribution(1, 100, liked: true),
            Contribution(2, 100, liked: true),
        ];

        // act
        var candidate = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options()).ShouldHaveSingleItem();

        // assert
        candidate.SeedCount.ShouldBe(2);
        candidate.Score.ShouldBe(4);
        candidate.Card.Reason.ShouldBe("Recommended for Seed 1 and Seed 2");
    }

    [Fact]
    public void RankAll_ExactDuplicateContribution_CountsSeedOnce()
    {
        // arrange
        var duplicate = Contribution(1, 100, liked: true);
        Contribution[] contributions = [duplicate, duplicate];

        // act
        var candidate = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options()).ShouldHaveSingleItem();

        // assert
        candidate.SeedCount.ShouldBe(1);
        candidate.Score.ShouldBe(2);
    }

    [Fact]
    public void RankAll_LibraryTitleWithAsymmetricSpacing_IsExcluded()
    {
        // arrange
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            [new OutsideLibraryRecommendationContribution(
                new MovieId(1),
                "Seed 1",
                Review.Liked,
                IsWatched: false,
                IsInWatchlist: false,
                100,
                "Candidate 100 ",
                2001,
                null)],
            [new OutsideLibraryMovieIdentity(null, " Candidate 100", 2001)]);

        // act
        var ranked = OutsideLibraryRanking.RankAll(snapshot, Options());

        // assert
        ranked.ShouldBeEmpty();
    }

    [Fact]
    public void IsMarkedSeedEligible_AdmitsOnlyLikedAndWatched()
    {
        // act
        var liked = OutsideLibraryRanking.IsMarkedSeedEligible(OutsideLibraryChoice.Liked);
        var watched = OutsideLibraryRanking.IsMarkedSeedEligible(OutsideLibraryChoice.Watched);

        // assert
        liked.ShouldBeTrue();
        watched.ShouldBeTrue();
        OutsideLibraryRanking.IsMarkedSeedEligible(OutsideLibraryChoice.NotInterested).ShouldBeFalse();
        OutsideLibraryRanking.IsMarkedSeedEligible(null).ShouldBeFalse();
    }

    [Fact]
    public void Rank_LikedAndWatchedSeeds_UseTwoAndOneWeights()
    {
        // arrange
        Contribution[] contributions =
        [
            Contribution(1, 100, liked: true),
            Contribution(2, 100, liked: true),
            Contribution(3, 101, liked: false),
            Contribution(4, 101, liked: false),
        ];

        // act
        var ranked = OutsideLibraryRanking.RankAll(Snapshot(contributions), Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([100, 101]);
        ranked.Select(candidate => candidate.Score).ShouldBe([4L, 2L]);
        ranked.Select(candidate => candidate.SeedCount).ShouldBe([2, 2]);
    }

    [Fact]
    public void Rank_EqualScores_OrdersByAscendingTmdbId()
    {
        // arrange
        Contribution[] contributions =
        [
            Contribution(1, 300, liked: true),
            Contribution(2, 300, liked: true),
            Contribution(3, 200, liked: true),
            Contribution(4, 200, liked: true),
        ];

        // act
        var cards = OutsideLibraryRanking.Rank(Snapshot(contributions), Options());

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([200, 300]);
    }

    [Fact]
    public void RankAll_LibraryIdentityCandidates_AreExcluded_SingleSeedAdmitted_D4()
    {
        // arrange
        Contribution[] contributions =
        [
            Contribution(1, 100, liked: true),
            Contribution(2, 100, liked: true),
            Contribution(3, 101, liked: true),
            Contribution(4, 101, liked: true),
            Contribution(5, 102, liked: true),
        ];
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            contributions,
            [new OutsideLibraryMovieIdentity(101, "Other", null)]);

        // act
        var ranked = OutsideLibraryRanking.RankAll(snapshot, Options());

        // assert
        ranked.Select(candidate => candidate.TmdbId).ShouldBe([100, 102]);
    }

    [Fact]
    public void Rank_MoreThanTwentyEligibleCandidates_ReturnsTopTwenty()
    {
        // arrange
        var contributions = Enumerable.Range(1, 50)
            .SelectMany(source => new[]
            {
                Contribution(source, 100 + source, liked: true),
                Contribution(100 + source, 100 + source, liked: true),
            })
            .ToArray();

        // act
        var cards = OutsideLibraryRanking.Rank(Snapshot(contributions), Options());

        // assert
        cards.Count.ShouldBe(20);
        cards.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(101, 20));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void Partition_MixedCollectionsAndDeferrals_PreserveInvariants(
        int[] sourceSeeds,
        int[] candidateSeeds,
        int deferredSeed,
        int requestedSeed)
    {
        // arrange
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var snapshot = Snapshot(BuildPartitionContributions(sourceSeeds, candidateSeeds));
        var ranked = OutsideLibraryRanking.Ranked(snapshot, Options()).ToArray();
        var rankedIds = ranked.Select(candidate => candidate.TmdbId).ToArray();
        var deferredId = rankedIds.Length == 0
            ? -1
            : rankedIds[(int)(Math.Abs((long)deferredSeed) % rankedIds.Length)];
        Dictionary<int, CandidateImdbEvidence> cached = rankedIds
            .Where(id => id != deferredId)
            .ToDictionary(id => id, id => CompleteEvidence(CollectionFor(id), now));
        var requestedBatch = (int)(Math.Abs((long)requestedSeed) % 70) + 1;

        // act
        var partition = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            requestedBatch,
            cached,
            _ => null,
            now);
        // assert
        var batches = partition.Batches;
        var admitted = batches.SelectMany(batch => batch.Cards).ToArray();
        var batchByTmdbId = batches
            .SelectMany(batch => batch.Cards.Select(card => (card.TmdbId, batch.BatchNumber)))
            .ToDictionary(item => item.TmdbId, item => item.BatchNumber);
        var expectedIds = rankedIds.Where(id => id != deferredId).ToArray();

        CountersAreValid(partition.Counters, ranked.Length, rankedIds.Length, expectedIds.Length)
            .ShouldBeTrue("CountersAreValid");
        ServedBatchIsValid(partition, requestedBatch).ShouldBeTrue("ServedBatchIsValid");
        PlacementInvariantsHold(batches, admitted, expectedIds).ShouldBeTrue("PlacementInvariantsHold");
        CollectionSpreadIsValid(admitted, batchByTmdbId).ShouldBeTrue("CollectionSpreadIsValid");
        UncollectedUseEarliestVacancy(batches).ShouldBeTrue("UncollectedUseEarliestVacancy");
    }

    [Fact]
    public void Partition_SameCollectionLaterRank_MovesToNextBatch()
    {
        // arrange
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var snapshot = Snapshot(BuildPartitionContributions([0], [6, 1, 0, 7]));
        var rankedIds = OutsideLibraryRanking.Ranked(snapshot, Options())
            .Select(candidate => candidate.TmdbId)
            .ToArray();
        const int deferredId = 900;
        Dictionary<int, CandidateImdbEvidence> cached = rankedIds
            .Where(id => id != deferredId)
            .ToDictionary(id => id, id => CompleteEvidence(CollectionFor(id), now));

        // act
        var partition = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            1,
            cached,
            _ => null,
            now);

        // assert
        partition.Batches.Count.ShouldBe(2);
        partition.Batches[0].Cards.Select(card => card.TmdbId).ShouldBe([901, 907]);
        partition.Batches[1].Cards.Select(card => card.TmdbId).ShouldBe([906]);
        partition.Counters.Deferred.ShouldBe(1);
    }

    [Fact]
    public void Partition_ShrunkSeed15456944714137886856_Counterexample_PreservesInvariants() =>
        Partition_MixedCollectionsAndDeferrals_PreserveInvariants([0], [6, 7, 1, 0], 0, 0);

    private static bool CountersAreValid(
        OutsideLibraryEvidenceCounts counters,
        int rankedCount,
        int rankedIdCount,
        int expectedAdmitted) =>
        CoreCountersAreValid(counters, rankedCount, expectedAdmitted)
        && counters.Deferred == ExpectedDeferrals(rankedIdCount)
        && counters.Rejected == 0;

    private static bool CoreCountersAreValid(
        OutsideLibraryEvidenceCounts counters,
        int rankedCount,
        int expectedAdmitted) =>
        counters.Traversals == 1
        && counters.CandidateEvaluations == rankedCount
        && counters.OutboundResolutions == 0
        && counters.Admitted == expectedAdmitted;

    private static int ExpectedDeferrals(int rankedIdCount) => rankedIdCount == 0 ? 0 : 1;

    private static bool ServedBatchIsValid(
        OutsideLibraryPartitionEvidence partition,
        int requestedBatch)
    {
        var batches = partition.Batches;
        var expected = batches.Count == 0 || requestedBatch > batches.Count
            ? 1
            : requestedBatch;
        var expectedIds = batches.Count == 0
            ? []
            : batches[expected - 1].Cards.Select(card => card.TmdbId).ToArray();
        return partition.ServedBatch == expected
               && partition.ServedCards.Select(card => card.TmdbId).SequenceEqual(expectedIds);
    }

    private static bool PlacementInvariantsHold(
        IReadOnlyList<OutsideLibraryBatchPlacement> batches,
        IReadOnlyList<OutsideLibraryRecommendation> admitted,
        int[] expectedIds)
    {
        var admittedIds = admitted.Select(card => card.TmdbId).ToArray();
        return admittedIds.Length == expectedIds.Length
               && admittedIds.Distinct().Count() == admittedIds.Length
               && admittedIds.ToHashSet().SetEquals(expectedIds)
               && BatchesFollowRankedOrder(batches, expectedIds)
               && batches.All(batch => batch.Cards.Count <= OutsideLibraryCollectionSelection.MaxAdmitted)
               && batches.All(batch => batch.Collections.SetEquals(batch.Cards
                   .Select(card => CollectionFor(card.TmdbId))
                   .Where(collectionId => collectionId.HasValue)
                   .Select(collectionId => collectionId.GetValueOrDefault())));
    }

    private static bool BatchesFollowRankedOrder(
        IReadOnlyList<OutsideLibraryBatchPlacement> batches,
        int[] expectedIds) =>
        batches.All(batch =>
        {
            var batchIds = batch.Cards.Select(card => card.TmdbId).ToHashSet();
            return batch.Cards.Select(card => card.TmdbId)
                .SequenceEqual(expectedIds.Where(batchIds.Contains));
        });

    private static bool CollectionSpreadIsValid(
        IReadOnlyList<OutsideLibraryRecommendation> admitted,
        IReadOnlyDictionary<int, int> batchByTmdbId) =>
        admitted
            .Where(card => CollectionFor(card.TmdbId) is > 0)
            .GroupBy(card => CollectionFor(card.TmdbId).GetValueOrDefault())
            .All(group =>
            {
                var numbers = group.Select(card => batchByTmdbId[card.TmdbId]).ToArray();
                return numbers.Distinct().Count() == numbers.Length
                       && numbers.Zip(numbers.Skip(1), (first, second) => second > first).All(ok => ok);
            });

    private static bool UncollectedUseEarliestVacancy(
        IReadOnlyList<OutsideLibraryBatchPlacement> batches) =>
        batches
            .SelectMany((batch, index) => batch.Cards
                .Where(card => CollectionFor(card.TmdbId) is null)
                .Select(_ => index))
            .All(index => index == 0 || batches.Take(index)
                .All(previous => previous.Cards.Count == OutsideLibraryCollectionSelection.MaxAdmitted));

    private static OutsideLibraryRecommendationContribution[] BuildPartitionContributions(
        int[] sourceSeeds,
        int[] candidateSeeds)
    {
        var sources = sourceSeeds
            .Select(value => (int)(Math.Abs((long)value) % 3) + 1)
            .Distinct()
            .Take(3)
            .ToArray();
        var tmdbIds = candidateSeeds
            .Select(value => (int)(Math.Abs((long)value) % 60) + 900)
            .Distinct()
            .Take(60)
            .ToArray();

        return [.. sources.SelectMany(source => tmdbIds.Select(tmdbId =>
                new OutsideLibraryRecommendationContribution(
                    new MovieId(source),
                    $"Seed {source}",
                    source % 2 == 0 ? Review.Liked : Review.None,
                    IsWatched: source % 2 != 0,
                    IsInWatchlist: false,
                    tmdbId,
                    $"Candidate {tmdbId}",
                    2001,
                    null)))];
    }

    private static int? CollectionFor(int tmdbId) =>
        tmdbId % 4 == 0 ? null : 1000 + tmdbId % 5;

    private static CandidateImdbEvidence CompleteEvidence(int? collectionId, DateTimeOffset now) =>
        new("tt0000001", collectionId, 8.0m, 5000, CandidateEvidenceOutcome.Complete, now.AddDays(30));

    private static OutsideLibraryRecommendationContribution Contribution(
        int sourceId,
        int tmdbId,
        bool liked) =>
        new(
            new MovieId(sourceId),
            $"Seed {sourceId}",
            liked ? Review.Liked : Review.None,
            IsWatched: !liked,
            IsInWatchlist: false,
            tmdbId,
            $"Candidate {tmdbId}",
            2001,
            null);

    private static Contribution Marked(
        int markedTmdbId,
        int candidateTmdbId,
        OutsideLibraryChoice choice,
        string choiceTitle) =>
        new(
            new MovieId(markedTmdbId),
            choiceTitle,
            Review.None,
            false,
            false,
            candidateTmdbId,
            $"Candidate {candidateTmdbId}",
            2001,
            null,
            new OutsideLibraryMarkedSeed(markedTmdbId, choiceTitle, choice));

    private static IEnumerable<OutsideLibraryRecommendationContribution> BuildContributions(
        int[] sourceSeeds,
        int[] tmdbSeeds)
    {
        var sources = sourceSeeds
            .Select(value => (int)(Math.Abs((long)value) % 6) + 1)
            .Distinct()
            .Take(6)
            .ToArray();
        var tmdbIds = tmdbSeeds
            .Select(value => (int)(Math.Abs((long)value) % 8) + 100)
            .Distinct()
            .Take(8)
            .ToArray();

        return sources.SelectMany(source => tmdbIds.Select(tmdbId =>
            new OutsideLibraryRecommendationContribution(
                new MovieId(source),
                $"Seed {source}",
                source % 2 == 0 ? Review.Liked : Review.None,
                IsWatched: source % 2 != 0,
                IsInWatchlist: false,
                tmdbId,
                $"Candidate {tmdbId}",
                2001,
                null)));
    }

    private static OutsideLibraryRecommendationSnapshot Snapshot(
        IEnumerable<OutsideLibraryRecommendationContribution> contributions) =>
        new([.. contributions], []);

    private static RecommendationOptions Options() =>
        new() { DiscoveryWeightLiked = 2, DiscoveryWeightWatched = 1 };

    private static string Describe(OutsideLibraryRankedCandidate candidate) =>
        string.Concat(
            candidate.TmdbId,
            ":",
            candidate.Score,
            ":",
            candidate.SeedCount,
            ":",
            candidate.Card.Title,
            ":",
            candidate.Card.Reason);
}

internal sealed record OutsideLibraryEvidenceCounts(
    int Traversals,
    int CandidateEvaluations,
    int OutboundResolutions,
    int LocalEvaluations,
    int Admitted,
    int Deferred,
    int Rejected);

internal sealed record OutsideLibraryBatchPlacement(
    int BatchNumber,
    IReadOnlyList<OutsideLibraryRecommendation> Cards,
    IReadOnlySet<int> Collections);

internal sealed record OutsideLibraryPartitionEvidence(
    IReadOnlyList<OutsideLibraryBatchPlacement> Batches,
    int ServedBatch,
    IReadOnlyList<OutsideLibraryRecommendation> ServedCards,
    OutsideLibraryEvidenceCounts Counters);

internal static class OutsideLibraryPartitionEvidenceBuilder
{
    private static readonly DateTimeOffset DefaultNow = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    public static OutsideLibraryPartitionEvidence Partition(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        int requestedBatch,
        IReadOnlyDictionary<int, CandidateImdbEvidence> cachedEvidence,
        Func<int, CandidateImdbEvidence?>? resolveEvidence = null,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(cachedEvidence);

        var counters = new PartitionCounters();
        var lookup = CreateLookup(cachedEvidence, resolveEvidence, now ?? DefaultNow, counters);
        var batches = new List<List<OutsideLibraryRecommendation>>();
        var collections = new List<HashSet<int>>();

        foreach (var candidate in OutsideLibraryRanking.Ranked(snapshot, options))
        {
            counters.CandidateEvaluations++;
            var resolution = ResolveVerdict(lookup, candidate.TmdbId, counters);
            if (resolution.Verdict != OutsideLibraryVerdict.Admit)
            {
                CountVerdict(counters, resolution.Verdict);
                continue;
            }

            counters.Admitted++;
            Place(candidate.Card, CollectionId(resolution.Evidence), batches, collections);
        }

        var placements = ToPlacements(batches, collections);
        var served = ChooseServed(placements, requestedBatch);
        return new OutsideLibraryPartitionEvidence(
            placements,
            served.BatchNumber,
            served.Cards,
            counters.ToCounts());
    }

    private static OutsideLibraryEvidenceLookup CreateLookup(
        IReadOnlyDictionary<int, CandidateImdbEvidence> cachedEvidence,
        Func<int, CandidateImdbEvidence?>? resolveEvidence,
        DateTimeOffset now,
        PartitionCounters counters) =>
        new(
            cachedEvidence,
            now,
            tmdbId =>
            {
                var resolved = resolveEvidence?.Invoke(tmdbId);
                if (resolved is not null)
                {
                    counters.OutboundResolutions++;
                }

                return resolved;
            });

    private static Resolution ResolveVerdict(
        OutsideLibraryEvidenceLookup lookup,
        int tmdbId,
        PartitionCounters counters)
    {
        var fresh = lookup.Peek(tmdbId);
        if (fresh is not null)
        {
            counters.LocalEvaluations++;
        }

        var evidence = fresh ?? lookup.Resolve(tmdbId);
        return new Resolution(OutsideLibraryEligibility.Evaluate(evidence), evidence);
    }

    private static void CountVerdict(PartitionCounters counters, OutsideLibraryVerdict verdict)
    {
        if (verdict == OutsideLibraryVerdict.Defer)
        {
            counters.Deferred++;
            return;
        }

        counters.Rejected++;
    }

    private static int? CollectionId(CandidateImdbEvidence? evidence) =>
        evidence?.CollectionId is { } id && id > 0 ? id : null;

    private static void Place(
        OutsideLibraryRecommendation card,
        int? collectionId,
        List<List<OutsideLibraryRecommendation>> batches,
        List<HashSet<int>> collections)
    {
        var target = FindTargetBatch(collectionId, batches, collections);
        if (target < 0)
        {
            target = batches.Count;
            batches.Add([]);
            collections.Add([]);
        }

        batches[target].Add(card);
        if (collectionId is { } represented)
        {
            collections[target].Add(represented);
        }
    }

    private static int FindTargetBatch(
        int? collectionId,
        IReadOnlyList<List<OutsideLibraryRecommendation>> batches,
        IReadOnlyList<HashSet<int>> collections)
    {
        for (var index = 0; index < batches.Count; index++)
        {
            if (batches[index].Count >= OutsideLibraryCollectionSelection.MaxAdmitted
                || collectionId is { } occupied && collections[index].Contains(occupied))
            {
                continue;
            }

            return index;
        }

        return -1;
    }

    private static OutsideLibraryBatchPlacement[] ToPlacements(
        IReadOnlyList<List<OutsideLibraryRecommendation>> batches,
        IReadOnlyList<HashSet<int>> collections) =>
        [.. batches.Select((cards, index) => new OutsideLibraryBatchPlacement(
            index + 1,
            cards,
            collections[index]))];

    private static OutsideLibraryBatchPlacement ChooseServed(
        IReadOnlyList<OutsideLibraryBatchPlacement> placements,
        int requestedBatch)
    {
        if (requestedBatch > 0 && requestedBatch <= placements.Count)
        {
            return placements[requestedBatch - 1];
        }

        return placements.FirstOrDefault() ?? new OutsideLibraryBatchPlacement(1, [], new HashSet<int>());
    }

    private sealed record Resolution(OutsideLibraryVerdict Verdict, CandidateImdbEvidence? Evidence);

    private sealed class PartitionCounters
    {
        public int CandidateEvaluations { get; set; }
        public int OutboundResolutions { get; set; }
        public int LocalEvaluations { get; set; }
        public int Admitted { get; set; }
        public int Deferred { get; set; }
        public int Rejected { get; set; }

        public OutsideLibraryEvidenceCounts ToCounts() =>
            new(
                1,
                CandidateEvaluations,
                OutboundResolutions,
                LocalEvaluations,
                Admitted,
                Deferred,
                Rejected);
    }
}
