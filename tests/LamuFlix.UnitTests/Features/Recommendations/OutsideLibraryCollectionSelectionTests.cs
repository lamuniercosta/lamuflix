using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryCollectionSelectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Admit_PostDev589Ranking_ProducesTheOrderedFirstRowBaseline()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [300] = Complete(800),
            [301] = Complete(800),
            [302] = Complete(null),
            [303] = Complete(801),
            [304] = Complete(801),
            [305] = Failure(),
            [306] = Complete(null),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 300, liked: true),
            Marked(700, 300, "Marked Choice"),
            Contribution(3, 301, liked: true),
            Contribution(4, 301, liked: true),
            Contribution(5, 302, liked: true),
            Contribution(6, 302, liked: true),
            Contribution(7, 303, liked: true),
            Contribution(8, 303, liked: true),
            Contribution(9, 304, liked: true),
            Contribution(10, 304, liked: true),
            Contribution(11, 305, liked: true),
            Contribution(12, 306, liked: true),
        ];

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(Snapshot(contributions), Options(), lookup);

        // assert
        cards.ShouldBe([
            new OutsideLibraryRecommendation(300, "Candidate 300", 2001, null, "Recommended for Seed 1 and Marked Choice",
                [new OutsideLibrarySeed("movie:1", "Seed 1"), new OutsideLibrarySeed("tmdb:700", "Marked Choice")]),
            new OutsideLibraryRecommendation(302, "Candidate 302", 2001, null, "Recommended for Seed 5 and Seed 6",
                [new OutsideLibrarySeed("movie:5", "Seed 5"), new OutsideLibrarySeed("movie:6", "Seed 6")]),
            new OutsideLibraryRecommendation(303, "Candidate 303", 2001, null, "Recommended for Seed 7 and Seed 8",
                [new OutsideLibrarySeed("movie:7", "Seed 7"), new OutsideLibrarySeed("movie:8", "Seed 8")]),
            new OutsideLibraryRecommendation(306, "Candidate 306", 2001, null, "Recommended for Seed 12",
                [new OutsideLibrarySeed("movie:12", "Seed 12")]),
        ]);
    }

    [Fact]
    public void Partition_MixedCollections_AdmitsEachTitleOnceWithinCapacityAndCollectionUniqueness()
    {
        // arrange
        var ids = Enumerable.Range(500, 45).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => Complete(id < 530 ? 1000 + (id - 500) % 10 : null));

        // act
        var partition = PartitionEvidence(ids, evidence, requestedBatch: 2);

        // assert
        var all = partition.Batches.SelectMany(batch => batch.Cards).ToArray();
        partition.Batches.Select(batch => batch.Cards.Count).ShouldBe([20, 15, 10]);
        all.Select(card => card.TmdbId).Distinct().Count().ShouldBe(ids.Length);
        partition.Batches.ShouldAllBe(batch => batch.Cards.Count <= OutsideLibraryCollectionSelection.MaxAdmitted);
        partition.Batches.ShouldAllBe(batch =>
            batch.Collections.Count == batch.Cards.Count(card =>
                evidence[card.TmdbId].CollectionId.GetValueOrDefault() > 0));
        partition.ServedBatch.ShouldBe(2);
        partition.ServedCards.Select(card => card.TmdbId)
            .ShouldBe([.. ids.Skip(10).Take(10), .. ids.Skip(40)]);
    }

    [Fact]
    public void Partition_SameCollection_SpreadsAcrossBatchesInRankOrder()
    {
        // arrange
        var ids = Enumerable.Range(800, 5).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(id => id, _ => Complete(3000));

        // act
        var partition = PartitionEvidence(ids, evidence, requestedBatch: 3);

        // assert
        partition.Batches.Select(batch => batch.Cards.Single().TmdbId).ShouldBe(ids);
        partition.Batches.Select(batch => batch.BatchNumber).ShouldBe([1, 2, 3, 4, 5]);
        partition.ServedBatch.ShouldBe(3);
        partition.ServedCards.Select(card => card.TmdbId).ShouldBe([802]);
    }

    [Fact]
    public void Partition_UncollectedTitles_UseTheEarliestBatchWithRoom()
    {
        // arrange
        var ids = Enumerable.Range(600, 23).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => Complete(id < 620 ? 2000 + id : null));

        // act
        var partition = PartitionEvidence(ids, evidence, requestedBatch: 2);

        // assert
        partition.Batches[0].Cards.Count.ShouldBe(20);
        partition.Batches[1].Cards.Select(card => card.TmdbId).ShouldBe([620, 621, 622]);
        partition.ServedCards.Select(card => card.TmdbId).ShouldBe([620, 621, 622]);
    }

    [Fact]
    public void Partition_RankedPrefixSkippedForBatchOneCollection_IsPlacedBeforeTheSuffix()
    {
        // arrange
        var ids = Enumerable.Range(700, 22).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => Complete(id == 721 ? 2001 : id == 720 ? 2000 : 3000 + id));

        // act
        var partition = PartitionEvidence(ids, evidence, requestedBatch: int.MaxValue);

        // assert
        partition.Batches[0].Cards.Select(card => card.TmdbId).ShouldBe(ids.Take(20));
        partition.Batches[1].Cards.Select(card => card.TmdbId).ShouldBe([720, 721]);
        partition.ServedBatch.ShouldBe(1);
        partition.Counters.CandidateEvaluations.ShouldBe(ids.Length);
        partition.Counters.Traversals.ShouldBe(1);
        partition.Counters.OutboundResolutions.ShouldBe(0);
    }

    [Fact]
    public void Admit_FirstEligibleTitleRepresentsItsCollection()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(12),
            [202] = Complete(12),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
    }

    [Fact]
    public void Admit_KnownDuplicateCollection_IsSkippedBeforeAnyLookup()
    {
        // arrange
        List<int> lookups = [];
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(77),
            [202] = Complete(77),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return null;
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBeEmpty();
    }

    [Fact]
    public void Admit_UncollectedTitles_RemainIndependentlyEligible()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(null),
            [202] = Complete(null),
            [203] = Complete(null),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 3)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201, 202, 203]);
    }

    [Fact]
    public void Admit_TwentyFiveRepresentatives_ReturnsTheWholeListWithoutACap()
    {
        // arrange
        var evidence = Enumerable.Range(300, 25)
            .ToDictionary(id => id, id => Complete(1000 + id));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(300, 25)),
            Options(),
            lookup);

        // assert
        cards.Count.ShouldBe(25);
        cards.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(300, 25));
    }

    [Fact]
    public void Admit_WholeList_OneTitlePerCollectionBestRankedRetainedAndEveryUncollectedKept()
    {
        // arrange
        var evidence = Enumerable.Range(100, 50)
            .ToDictionary(id => id, id => Complete(id < 130 ? 5000 + (id % 5) : null));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(100, 50)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe(
            [100, 101, 102, 103, 104, .. Enumerable.Range(130, 20)]);
        Enumerable.Range(130, 20).ShouldAllBe(id => cards.Any(card => card.TmdbId == id));
        cards.GroupBy(card => evidence[card.TmdbId].CollectionId)
            .Where(group => group.Key is { } id && id > 0)
            .ShouldAllBe(group => group.Count() == 1);
    }

    [Fact]
    public void Admit_WholeList_FilterOrSortAfterwardsNeverReselectsACollectionRepresentative()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(77),
            [202] = Complete(77),
            [203] = Complete(null),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 201, liked: true),
            Contribution(2, 201, liked: true),
            Contribution(9, 202, liked: true),
            Contribution(9, 203, liked: true),
        ];

        // act
        var selected = OutsideLibraryCollectionSelection.Admit(
            Snapshot(contributions),
            Options(),
            lookup);
        var bySeed9 = selected.Where(card => card.Seeds.Any(seed => seed.Key == "movie:9")).ToArray();
        var sorted = selected.OrderByDescending(card => card.Title, StringComparer.Ordinal).ToArray();

        // assert
        selected.Select(card => card.TmdbId).ShouldBe([201, 203]);
        bySeed9.Select(card => card.TmdbId).ShouldBe([203]);
        sorted.Select(card => card.TmdbId).ShouldBe([203, 201]);
        selected.Where(card => card.Seeds.Any(seed => seed.Key == "movie:1"))
            .Select(card => card.TmdbId).ShouldBe([201]);
    }

    [Fact]
    public void Admit_LibraryAndMarkedSeeds_CarryProvenanceAlongsideTheUnchangedReason()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new() { [300] = Complete(null) };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 300, liked: true),
            Marked(700, 300, "Marked Choice"),
        ];

        // act
        var card = OutsideLibraryCollectionSelection.Admit(
            Snapshot(contributions),
            Options(),
            lookup).ShouldHaveSingleItem();

        // assert
        card.Reason.ShouldBe("Recommended for Seed 1 and Marked Choice");
        card.Seeds.Select(seed => seed.Key).ShouldBe(["movie:1", "tmdb:700"]);
        card.Seeds.Select(seed => seed.Title).ShouldBe(["Seed 1", "Marked Choice"]);
    }

    [Fact]
    public void Apply_SeedAndDecade_ItemsAreConjunctiveAndFacetsAreCrossFiltered()
    {
        // arrange
        var pinned = PinnedPipelineList();

        // act
        var result = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, "movie:9", 1990);

        // assert
        result.Items.ShouldBeEmpty();
        result.TotalCount.ShouldBe(0);
        result.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "Seed 1", 1),
            new OutsideLibrarySeedFacet("movie:2", "Seed 2", 1),
        ]);
        result.Facets.Decades.ShouldBe([new OutsideLibraryDecadeFacet(1980, 1)]);
    }

    [Fact]
    public void Apply_SeedOnly_DecadeFacetsCoverTheSeedFilteredPinnedList()
    {
        // arrange
        var pinned = PinnedPipelineList();

        // act
        var result = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, "movie:9", null);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([203]);
        result.TotalCount.ShouldBe(1);
        result.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "Seed 1", 2),
            new OutsideLibrarySeedFacet("movie:2", "Seed 2", 1),
            new OutsideLibrarySeedFacet("movie:9", "Seed 9", 1),
            new OutsideLibrarySeedFacet("tmdb:700", "Marked Choice", 1),
        ]);
        result.Facets.Decades.ShouldBe([new OutsideLibraryDecadeFacet(1980, 1)]);
    }

    [Fact]
    public void Apply_DecadeOnly_SeedFacetsCoverTheDecadeFilteredPinnedList()
    {
        // arrange
        var pinned = PinnedPipelineList();

        // act
        var result = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, null, 1990);

        // assert
        result.Items.Select(card => card.TmdbId).ShouldBe([201]);
        result.TotalCount.ShouldBe(1);
        result.Facets.Seeds.ShouldBe(
        [
            new OutsideLibrarySeedFacet("movie:1", "Seed 1", 1),
            new OutsideLibrarySeedFacet("movie:2", "Seed 2", 1),
        ]);
        result.Facets.Decades.ShouldBe(
        [
            new OutsideLibraryDecadeFacet(1980, 1),
            new OutsideLibraryDecadeFacet(1990, 1),
        ]);
    }

    [Fact]
    public void Apply_TruncatedAndPastEndPages_FacetsAndTotalCoverTheWholePinnedList()
    {
        // arrange
        var pinned = PinnedPipelineList();
        OutsideLibrarySeedFacet[] expectedSeeds =
        [
            new("movie:1", "Seed 1", 2),
            new("movie:2", "Seed 2", 1),
            new("movie:9", "Seed 9", 1),
            new("tmdb:700", "Marked Choice", 1),
        ];
        OutsideLibraryDecadeFacet[] expectedDecades =
        [
            new(1990, 1),
        ];

        // act
        var truncated = OutsideLibraryPagePipeline.Apply(pinned, 1, 1, OutsideLibrarySort.Match, "movie:1", null);
        var pastEnd = OutsideLibraryPagePipeline.Apply(pinned, 99, 1, OutsideLibrarySort.Match, "movie:1", null);

        // assert
        truncated.Items.Select(card => card.TmdbId).ShouldBe([201]);
        truncated.TotalCount.ShouldBe(2);
        truncated.Facets.Seeds.ShouldBe(expectedSeeds);
        truncated.Facets.Decades.ShouldBe(expectedDecades);
        pastEnd.Items.ShouldBeEmpty();
        pastEnd.TotalCount.ShouldBe(2);
        pastEnd.Facets.Seeds.ShouldBe(expectedSeeds);
        pastEnd.Facets.Decades.ShouldBe(expectedDecades);
    }

    [Fact]
    public void Apply_NoFilters_UnknownYearCardCountsInSeedFacetsButNotDecadesOrDecadeFilter()
    {
        // arrange
        var pinned = PinnedPipelineList();

        // act
        var unfiltered = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, null, null);
        var decadeFiltered = OutsideLibraryPagePipeline.Apply(pinned, 1, 20, OutsideLibrarySort.Match, null, 1990);

        // assert
        unfiltered.Items.Select(card => card.TmdbId).ShouldBe([201, 203, 204]);
        unfiltered.Facets.Seeds.ShouldContain(new OutsideLibrarySeedFacet("movie:1", "Seed 1", 2));
        unfiltered.Facets.Decades.Select(facet => facet.Count).Sum().ShouldBe(2);
        decadeFiltered.Items.Select(card => card.TmdbId).ShouldBe([201]);
    }

    private static IReadOnlyList<OutsideLibraryRecommendation> PinnedPipelineList()
    {
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(77),
            [202] = Complete(77),
            [203] = Complete(null),
            [204] = Complete(null),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);
        OutsideLibraryRecommendationContribution[] contributions =
        [
            Contribution(1, 201, liked: true, year: 1994),
            Contribution(2, 201, liked: true, year: 1994),
            Contribution(9, 202, liked: true, year: 1994),
            Contribution(10, 202, liked: true, year: 1994),
            Contribution(9, 203, liked: true, year: 1987),
            Marked(700, 203, "Marked Choice", year: 1987),
            Contribution(1, 204, liked: true, year: null),
        ];

        var pinned = OutsideLibraryCollectionSelection.Admit(Snapshot(contributions), Options(), lookup);
        pinned.Select(card => card.TmdbId).ShouldBe([201, 203, 204]);
        return pinned;
    }

    [Fact]
    public void Admit_BackfillsBeyondTheFormerTopTwentyCutOff()
    {
        // arrange
        var evidence = Enumerable.Range(400, 25)
            .ToDictionary(id => id, id => id < 420 ? Failure() : Complete(null));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(400, 25)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(420, 5));
    }

    [Fact]
    public void Admit_MembershipKnownDuringResolution_IsRecheckedBeforeAdmission()
    {
        // arrange
        List<int> lookups = [];
        var evidence = new Dictionary<int, CandidateImdbEvidence>
        {
            [201] = Complete(45),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return Complete(45);
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(
            [
                Contribution(1, 201, liked: true),
                Contribution(2, 201, liked: true),
                Contribution(3, 202, liked: false),
                Contribution(4, 202, liked: false),
            ]),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBe([202]);
    }

    [Fact]
    public void Admit_FreshCachedMembership_IsUsedUntilExpiryWithoutARefresh()
    {
        // arrange
        List<int> lookups = [];
        var evidence = new Dictionary<int, CandidateImdbEvidence>
        {
            [201] = Complete(12, Now.AddDays(30)),
            [202] = Complete(12, Now.AddDays(30)),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return null;
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBeEmpty();
    }

    [Fact]
    public void Admit_FresherLocalMembership_WinsWithoutARemoteRefresh()
    {
        // arrange
        List<int> lookups = [];
        var evidence = new Dictionary<int, CandidateImdbEvidence>
        {
            [201] = Complete(12, Now.AddDays(30)),
            [202] = Complete(99, Now.AddDays(1)),
        };
        Dictionary<int, CandidateImdbEvidence> fresher = new()
        {
            [202] = Complete(12, Now.AddDays(30)),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return null;
            },
            fresher);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBeEmpty();
    }

    [Fact]
    public void Admit_ExpiredCachedMembership_AllowsResolutionAndStillSkipsADuplicate()
    {
        // arrange
        List<int> lookups = [];
        var evidence = new Dictionary<int, CandidateImdbEvidence>
        {
            [201] = Complete(12, Now.AddDays(30)),
            [202] = Complete(12, Now.AddDays(-1)),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return Complete(12, Now.AddDays(30));
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBe([202]);
    }

    [Fact]
    public void Admit_ChosenExactIdExcluded_SameCollectionSiblingFillsTheSlot()
    {
        // arrange
        List<int> lookups = [];
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(77),
            [202] = Complete(77),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return null;
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)).WithoutChosenIds(new HashSet<int> { 201 }),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([202]);
        lookups.ShouldBeEmpty();
    }

    [Fact]
    public void RankAll_ChosenContributionExcluded_RemainingSeedWeightIsUnchanged()
    {
        // arrange
        var full = Snapshot(Contributions(201, 2));
        var filtered = full.WithoutChosenIds(new HashSet<int> { 201 });

        // act
        var fullScore = OutsideLibraryRanking.RankAll(full, Options())
            .Single(candidate => candidate.TmdbId == 202).Score;
        var filteredScore = OutsideLibraryRanking.RankAll(filtered, Options())
            .Single(candidate => candidate.TmdbId == 202).Score;

        // assert
        filteredScore.ShouldBe(fullScore);
        filteredScore.ShouldBe(4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Select_NonPositiveBatch_ThrowsArgumentOutOfRange(int requestedBatch)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(() =>
            OutsideLibraryCollectionSelection.Select(
                Snapshot(Contributions(201, 2)),
                Options(),
                new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now),
                requestedBatch));

        // assert
        failure.ParamName.ShouldBe("requestedBatch");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task SelectAsync_NonPositiveBatch_ThrowsArgumentOutOfRange(int requestedBatch)
    {
        // act
        var failure = await Should.ThrowAsync<ArgumentOutOfRangeException>(() =>
            OutsideLibraryCollectionSelection.SelectAsync(
                Snapshot(Contributions(201, 2)),
                Options(),
                new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now),
                requestedBatch,
                TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("requestedBatch");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SelectRanked_NonPositiveBatch_ThrowsArgumentOutOfRange(int requestedBatch)
    {
        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(() =>
            OutsideLibraryCollectionSelection.SelectRanked(
                Snapshot(Contributions(201, 2)),
                Options(),
                requestedBatch));

        // assert
        failure.ParamName.ShouldBe("requestedBatch");
    }

    [Fact]
    public void Select_AllRejected_ReturnsEmptyFirstBatch()
    {
        // arrange
        var evidence = Enumerable.Range(400, 5).ToDictionary(id => id, _ => Failure());
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var selection = OutsideLibraryCollectionSelection.Select(
            Snapshot(Contributions(400, 5)),
            Options(),
            lookup,
            2);

        // assert
        selection.ServedBatch.ShouldBe(1);
        selection.Cards.ShouldBeEmpty();
    }

    [Fact]
    public void Admit_NullSnapshot_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryCollectionSelection.Admit(null!, Options(), new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now)));

        // assert
        failure.ParamName.ShouldBe("snapshot");
    }

    [Fact]
    public void Admit_NullOptions_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            OutsideLibraryCollectionSelection.Admit(
                Snapshot(Contributions(201, 2)),
                // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
                null!,
                new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now)));

        // assert
        failure.ParamName.ShouldBe("options");
    }

    [Fact]
    public void Admit_NullEvidence_ThrowsArgumentNullException()
    {
        // act
        var failure = Should.Throw<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            OutsideLibraryCollectionSelection.Admit(Snapshot(Contributions(201, 2)), Options(), null!));

        // assert
        failure.ParamName.ShouldBe("evidence");
    }

    [Fact]
    public async Task AdmitAsync_NullSnapshot_ThrowsArgumentNullException()
    {
        // act
        var failure = await Should.ThrowAsync<ArgumentNullException>(() =>
            OutsideLibraryCollectionSelection.AdmitAsync(
                // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
                null!,
                Options(),
                new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now),
                TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("snapshot");
    }

    [Fact]
    public async Task AdmitAsync_NullOptions_ThrowsArgumentNullException()
    {
        // act
        var failure = await Should.ThrowAsync<ArgumentNullException>(() =>
            OutsideLibraryCollectionSelection.AdmitAsync(
                Snapshot(Contributions(201, 2)),
                // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
                null!,
                new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now),
                TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("options");
    }

    [Fact]
    public async Task AdmitAsync_NullEvidence_ThrowsArgumentNullException()
    {
        // act
        var failure = await Should.ThrowAsync<ArgumentNullException>(() =>
            OutsideLibraryCollectionSelection.AdmitAsync(
                Snapshot(Contributions(201, 2)),
                Options(),
                // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
                null!,
                TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("evidence");
    }

    [Fact]
    public async Task AdmitAsync_TwentyFiveRepresentatives_ReturnsTheWholeListWithoutACap()
    {
        // arrange
        var evidence = Enumerable.Range(300, 25)
            .ToDictionary(id => id, id => Complete(1000 + id));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = await OutsideLibraryCollectionSelection.AdmitAsync(
            Snapshot(Contributions(300, 25)),
            Options(),
            lookup,
            TestContext.Current.CancellationToken);

        // assert
        cards.Count.ShouldBe(25);
        cards.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(300, 25));
    }

    [Fact]
    public async Task SelectAsync_WholeList_RejectedDuplicateDoesNotClaimItsCollection()
    {
        // arrange
        var ids = Enumerable.Range(900, 22).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => id == 901 ? Complete(6000) with { Rating = 3.0m } : Complete(6000));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var selection = await OutsideLibraryCollectionSelection.SelectAsync(
            Snapshot(Contributions(ids[0], ids.Length)),
            Options(),
            lookup,
            2,
            TestContext.Current.CancellationToken);

        // assert
        selection.ServedBatch.ShouldBe(1);
        selection.Cards.Select(card => card.TmdbId).ShouldBe([900]);
    }

    [Fact]
    public async Task AdmitAsync_KnownDuplicateCollection_IsSkippedBeforeAnyLookup()
    {
        // arrange
        List<int> lookups = [];
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(77),
            [202] = Complete(77),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return null;
            });

        // act
        var cards = await OutsideLibraryCollectionSelection.AdmitAsync(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup,
            TestContext.Current.CancellationToken);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201]);
        lookups.ShouldBeEmpty();
    }

    [Fact]
    public void Admit_AgreementGroupPrecedesSingleSeedAtEqualScore_D4()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [100] = Complete(null),
            [200] = Complete(null),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(
            [
                Contribution(1, 100, liked: true),
                Contribution(2, 200, liked: false),
                Contribution(3, 200, liked: false),
            ]),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([200, 100]);
    }

    [Fact]
    public void Admit_ZeroCollectionId_RemainsIndependentlyEligible()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> evidence = new()
        {
            [201] = Complete(0),
            [202] = Complete(0),
        };
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(
            Snapshot(Contributions(201, 2)),
            Options(),
            lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201, 202]);
    }

    [Fact]
    public void Select_ReturnsTheWholeListWithOneTitlePerCollection()
    {
        // arrange
        var ids = Enumerable.Range(500, 45).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => Complete(id < 530 ? 1000 + (id - 500) % 10 : null));
        var snapshot = Snapshot(Contributions(ids[0], ids.Length));
        var lookup = new OutsideLibraryEvidenceLookup(evidence, Now);

        // act
        var selection = OutsideLibraryCollectionSelection.Select(snapshot, Options(), lookup, 2);

        // assert
        selection.ServedBatch.ShouldBe(1);
        selection.Cards.Select(card => card.TmdbId)
            .ShouldBe([.. ids.Take(10), .. ids.Skip(30)]);
    }

    [Fact]
    public void Select_WholeList_RetainsSuffixBeyondTwentyWithoutReResolution()
    {
        // arrange
        var ids = Enumerable.Range(700, 25).ToArray();
        var resolutions = new List<int>();
        Dictionary<int, CandidateImdbEvidence> evidence = ids.ToDictionary(
            id => id,
            id => Complete(id == 720 ? 3700 : id < 720 ? 3000 + id : 4000 + id));
        var lookup = new OutsideLibraryEvidenceLookup(
            evidence,
            Now,
            tmdbId =>
            {
                resolutions.Add(tmdbId);
                return null;
            });

        // act
        var selection = OutsideLibraryCollectionSelection.Select(
            Snapshot(Contributions(ids[0], ids.Length)),
            Options(),
            lookup,
            2);

        // assert
        selection.ServedBatch.ShouldBe(1);
        selection.Cards.Select(card => card.TmdbId).ShouldBe(ids.Where(id => id != 720));
        resolutions.ShouldBeEmpty();
    }

    [Fact]
    public void Select_ColdDeepWrap_ReusesBatchOneBuiltWithinTheSameRequestBudget()
    {
        // arrange
        var ids = Enumerable.Range(1, 25).ToArray();
        var snapshot = Snapshot(Contributions(ids[0], ids.Length));
        Dictionary<int, CandidateImdbEvidence> resolved = [];
        var charges = 0;
        CandidateImdbEvidence? ResolveWithinBudget(int tmdbId)
        {
            if (charges >= 20)
            {
                return null;
            }

            charges++;
            var found = Complete(tmdbId == 1 ? 4000 : 5000 + tmdbId);
            resolved[tmdbId] = found;
            return found;
        }

        // act
        var secondPassResolutions = 0;
        var first = OutsideLibraryCollectionSelection.Select(
            snapshot,
            Options(),
            new OutsideLibraryEvidenceLookup(new Dictionary<int, CandidateImdbEvidence>(), Now, ResolveWithinBudget),
            1);
        var wrap = OutsideLibraryCollectionSelection.Select(
            snapshot,
            Options(),
            new OutsideLibraryEvidenceLookup(resolved, Now, _ =>
            {
                secondPassResolutions++;
                return null;
            }),
            int.MaxValue);

        // assert
        first.Cards.Select(card => card.TmdbId).ShouldBe(ids.Take(20));
        charges.ShouldBe(20);
        wrap.ServedBatch.ShouldBe(1);
        wrap.Cards.Select(card => card.TmdbId)
            .ShouldBe(first.Cards.Select(card => card.TmdbId));
        secondPassResolutions.ShouldBe(5);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Select_WholeList_RespectsUniquenessAndMembership(
        int[] candidateSeeds,
        int[] collectionSeeds,
        int requestedSeed)
    {
        // arrange
        var ids = candidateSeeds
            .Select(value => (int)(Math.Abs((long)value) % 500) + 1000)
            .Distinct()
            .Take(30)
            .ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = ids
            .Select((id, index) => (id, index))
            .ToDictionary(
                item => item.id,
                item => Complete(CollectionFor(item.index, collectionSeeds)));
        var requestedBatch = (int)(Math.Abs((long)requestedSeed) % 4) + 1;

        // act
        var selection = OutsideLibraryCollectionSelection.Select(
            Snapshot(Contributions(ids)),
            Options(),
            new OutsideLibraryEvidenceLookup(evidence, Now),
            requestedBatch);

        // assert
        return selection.ServedBatch == 1
            && selection.Cards.Select(card => card.TmdbId).Distinct().Count() == selection.Cards.Count
            && selection.Cards.All(card => evidence.ContainsKey(card.TmdbId))
            && AdmittedCollectionsAreUnique(selection.Cards, evidence);
    }

    private static int? CollectionFor(int index, int[] collectionSeeds)
    {
        if (collectionSeeds.Length == 0 || Math.Abs((long)collectionSeeds[index % collectionSeeds.Length]) % 3 == 0)
        {
            return null;
        }

        return (int)(Math.Abs((long)collectionSeeds[index % collectionSeeds.Length]) % 5) + 700;
    }

    private static bool AdmittedCollectionsAreUnique(
        IReadOnlyList<OutsideLibraryRecommendation> cards,
        IReadOnlyDictionary<int, CandidateImdbEvidence> evidence) =>
        cards
            .Select(card => evidence[card.TmdbId].CollectionId)
            .Where(collectionId => collectionId is { } id && id > 0)
            .Distinct()
            .Count()
        == cards.Count(card => evidence[card.TmdbId].CollectionId is { } id && id > 0);

    private static IEnumerable<OutsideLibraryRecommendationContribution> Contributions(int[] tmdbIds) =>
        tmdbIds.SelectMany((tmdbId, index) => (OutsideLibraryRecommendationContribution[])
        [
            Contribution(index * 2 + 1, tmdbId, liked: true),
            Contribution(index * 2 + 2, tmdbId, liked: true),
        ]);

    private static OutsideLibraryPartitionEvidence PartitionEvidence(
        int[] tmdbIds,
        IReadOnlyDictionary<int, CandidateImdbEvidence> evidence,
        int requestedBatch) =>
        OutsideLibraryPartitionEvidenceBuilder.Partition(
            Snapshot(Contributions(tmdbIds[0], tmdbIds.Length)),
            Options(),
            requestedBatch,
            evidence,
            now: Now);

    private static OutsideLibraryRecommendationContribution Marked(
        int markedTmdbId,
        int candidateTmdbId,
        string choiceTitle,
        int? year = 2001) =>
        new(
            new MovieId(markedTmdbId),
            "Marked",
            Review.None,
            false,
            false,
            candidateTmdbId,
            $"Candidate {candidateTmdbId}",
            year,
            null,
            new OutsideLibraryMarkedSeed(markedTmdbId, choiceTitle, OutsideLibraryChoice.Liked));

    private static CandidateImdbEvidence Complete(int? collectionId, DateTimeOffset? expiresAtUtc = null) =>
        new(
            "tt0111161",
            collectionId,
            8.0m,
            5000,
            CandidateEvidenceOutcome.Complete,
            expiresAtUtc ?? Now.AddDays(30));

    private static CandidateImdbEvidence Failure() =>
        new("tt0111161", null, 3.0m, 5000, CandidateEvidenceOutcome.Complete, Now.AddDays(30));

    private static IEnumerable<OutsideLibraryRecommendationContribution> Contributions(
        int firstTmdbId,
        int count) =>
        Enumerable.Range(0, count)
            .SelectMany(index => (OutsideLibraryRecommendationContribution[])
            [
                Contribution(index * 2 + 1, firstTmdbId + index, liked: true),
                Contribution(index * 2 + 2, firstTmdbId + index, liked: true),
            ]);

    private static OutsideLibraryRecommendationContribution Contribution(
        int sourceId,
        int tmdbId,
        bool liked,
        int? year = 2001) =>
        new(
            new MovieId(sourceId),
            $"Seed {sourceId}",
            liked ? Review.Liked : Review.None,
            IsWatched: !liked,
            IsInWatchlist: false,
            tmdbId,
            $"Candidate {tmdbId}",
            year,
            null);

    private static OutsideLibraryRecommendationSnapshot Snapshot(
        IEnumerable<OutsideLibraryRecommendationContribution> contributions) =>
        new([.. contributions], []);

    private static RecommendationOptions Options() =>
        new() { DiscoveryWeightLiked = 2, DiscoveryWeightWatched = 1 };
}
