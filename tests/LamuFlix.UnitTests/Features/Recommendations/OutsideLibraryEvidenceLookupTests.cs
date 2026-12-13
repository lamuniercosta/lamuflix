using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Adapters;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryEvidenceLookupTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Partition_DeferredEvidence_LeavesRequestedBatchShortAndValid()
    {
        // arrange
        var tmdbIds = Enumerable.Range(1, 5).ToArray();
        Dictionary<int, CandidateImdbEvidence> evidence = tmdbIds
            .Where(id => id != 2)
            .ToDictionary(id => id, _ => CompleteEvidence(null));

        // act
        var partition = OutsideLibraryPartitionEvidenceBuilder.Partition(
            Snapshot(tmdbIds),
            Options(),
            requestedBatch: 1,
            cachedEvidence: evidence,
            resolveEvidence: _ => null,
            now: Now);

        // assert
        var served = partition.ServedCards;
        served.Select(card => card.TmdbId).ShouldBe([1, 3, 4, 5]);
        partition.ServedBatch.ShouldBe(1);
        partition.Batches.Count.ShouldBe(1);
        served.Count.ShouldBeLessThan(OutsideLibraryCollectionSelection.MaxAdmitted);
        served.Select(card => card.TmdbId).Distinct().Count().ShouldBe(served.Count);
        partition.Batches.ShouldAllBe(batch => batch.Cards.Count <= OutsideLibraryCollectionSelection.MaxAdmitted);
        partition.Batches.ShouldAllBe(batch => batch.Collections.Count == 0);
        partition.Counters.Deferred.ShouldBe(1);
        partition.Counters.Traversals.ShouldBe(1);
        partition.Counters.CandidateEvaluations.ShouldBe(tmdbIds.Length);
    }

    [Fact]
    public void Partition_ColdBudgetDeepWrap_ReusesFirstPassBatchOneWithoutOutboundSpend()
    {
        // arrange
        var tmdbIds = Enumerable.Range(1, 25).ToArray();
        var snapshot = Snapshot(tmdbIds);
        Dictionary<int, CandidateImdbEvidence> resolved = [];
        var charges = 0;
        CandidateImdbEvidence? ResolveWithinBudget(int tmdbId)
        {
            if (charges >= 20)
            {
                return null;
            }

            charges++;
            var found = CompleteEvidence(tmdbId == 1 ? 4000 : 5000 + tmdbId);
            resolved[tmdbId] = found;
            return found;
        }

        // act
        var first = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            requestedBatch: 1,
            cachedEvidence: new Dictionary<int, CandidateImdbEvidence>(),
            resolveEvidence: ResolveWithinBudget,
            now: Now);
        var wrap = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            requestedBatch: int.MaxValue,
            cachedEvidence: resolved,
            resolveEvidence: _ => null,
            now: Now);

        // assert
        first.Batches.Count.ShouldBe(1);
        first.Batches[0].Cards.Select(card => card.TmdbId).ShouldBe(tmdbIds.Take(20));
        first.Counters.OutboundResolutions.ShouldBe(20);
        charges.ShouldBe(20);
        first.Counters.Traversals.ShouldBe(1);
        wrap.ServedBatch.ShouldBe(1);
        wrap.ServedCards.Select(card => card.TmdbId)
            .ShouldBe(first.Batches[0].Cards.Select(card => card.TmdbId));
        wrap.Counters.OutboundResolutions.ShouldBe(0);
        wrap.Counters.LocalEvaluations.ShouldBeGreaterThanOrEqualTo(20);
        wrap.Counters.CandidateEvaluations.ShouldBe(tmdbIds.Length);
        wrap.Counters.Traversals.ShouldBe(1);
    }

    [Fact]
    public void Partition_VeryDeepOutOfRangeRequest_WrapsWithoutRawNWorkspace()
    {
        // arrange
        var tmdbIds = Enumerable.Range(1, 3).ToArray();
        var snapshot = Snapshot(tmdbIds);
        Dictionary<int, CandidateImdbEvidence> evidence = tmdbIds
            .ToDictionary(id => id, _ => CompleteEvidence(null));
        CandidateImdbEvidence? ForbiddenResolution(int _) =>
            throw new InvalidOperationException("A deep request must not resolve cached candidates.");

        _ = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            requestedBatch: 1,
            cachedEvidence: evidence,
            resolveEvidence: ForbiddenResolution,
            now: Now);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // act
        var partition = OutsideLibraryPartitionEvidenceBuilder.Partition(
            snapshot,
            Options(),
            requestedBatch: int.MaxValue,
            cachedEvidence: evidence,
            resolveEvidence: ForbiddenResolution,
            now: Now);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // assert
        partition.ServedBatch.ShouldBe(1);
        partition.ServedCards.Select(card => card.TmdbId).ShouldBe(tmdbIds);
        partition.Batches.Count.ShouldBe(1);
        partition.Counters.Traversals.ShouldBe(1);
        partition.Counters.CandidateEvaluations.ShouldBe(tmdbIds.Length);
        partition.Counters.OutboundResolutions.ShouldBe(0);
        partition.Counters.LocalEvaluations.ShouldBe(tmdbIds.Length);
        allocated.ShouldBeLessThan(64 * 1024);
    }

    [Fact]
    public async Task ResolveAsync_WithoutAsyncResolver_FallsBackToSyncResolver()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> cached = new()
        {
            [201] = Expired(),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            cached,
            Now,
            _ => Fresh());

        // act
        var resolved = await lookup.ResolveAsync(201, TestContext.Current.CancellationToken);

        // assert
        resolved.ShouldBe(Fresh());
    }

    [Fact]
    public void Peek_EqualExpiry_PrefersCachedBaseline()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> cached = new()
        {
            [201] = Baseline(),
        };
        Dictionary<int, CandidateImdbEvidence> fresher = new()
        {
            [201] = FresherSameExpiry(),
        };
        var lookup = new OutsideLibraryEvidenceLookup(cached, Now, fresherEvidence: fresher);

        // act
        var peeked = lookup.Peek(201);

        // assert
        peeked.ShouldBe(Baseline());
    }

    [Fact]
    public void Peek_ExpiryExactlyNow_IsStale()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> cached = new()
        {
            [201] = new CandidateImdbEvidence(
                "tt0111161",
                null,
                8.0m,
                5000,
                CandidateEvidenceOutcome.Complete,
                Now),
        };
        var lookup = new OutsideLibraryEvidenceLookup(cached, Now);

        // act
        var peeked = lookup.Peek(201);

        // assert
        peeked.ShouldBeNull();
    }

    [Fact]
    public void Resolve_ExpiryExactlyNow_FallsBackToSyncResolver()
    {
        // arrange
        List<int> lookups = [];
        Dictionary<int, CandidateImdbEvidence> cached = new()
        {
            [201] = new CandidateImdbEvidence(
                "tt0111161",
                null,
                8.0m,
                5000,
                CandidateEvidenceOutcome.Complete,
                Now),
        };
        var lookup = new OutsideLibraryEvidenceLookup(
            cached,
            Now,
            tmdbId =>
            {
                lookups.Add(tmdbId);
                return Fresh();
            });

        // act
        var resolved = lookup.Resolve(201);

        // assert
        resolved.ShouldBe(Fresh());
        lookups.ShouldBe([201]);
    }

    [Fact]
    public void Admit_AdmissionBuild_NeverExceedsTwentyLiveLookups()
    {
        // arrange
        var tmdbIds = Enumerable.Range(100, 25).ToArray();
        var budget = new OutsideLibraryEvidenceBudget(1000, DateOnly.FromDateTime(Now.UtcDateTime));
        List<int> liveLookups = [];
        var lookup = new OutsideLibraryEvidenceLookup(
            new Dictionary<int, CandidateImdbEvidence>(),
            Now,
            tmdbId =>
            {
                if (!budget.TryStartSend())
                {
                    return null;
                }

                liveLookups.Add(tmdbId);
                return CompleteEvidence(null);
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(Snapshot(tmdbIds), Options(), lookup);

        // assert
        budget.Ceiling.ShouldBe(OutsideLibraryCollectionSelection.MaxAdmitted);
        budget.UsedSends.ShouldBeLessThanOrEqualTo(20);
        liveLookups.Count.ShouldBe(20);
        cards.Select(card => card.TmdbId).ShouldBe(tmdbIds.Take(20));
    }

    [Fact]
    public void Admit_UsableCachedEvidence_AdmitsWithoutALiveLookupForThatCandidate()
    {
        // arrange
        Dictionary<int, CandidateImdbEvidence> cached = new()
        {
            [201] = CompleteEvidence(null),
        };
        List<int> liveLookups = [];
        var lookup = new OutsideLibraryEvidenceLookup(
            cached,
            Now,
            tmdbId =>
            {
                liveLookups.Add(tmdbId);
                return CompleteEvidence(null);
            });

        // act
        var cards = OutsideLibraryCollectionSelection.Admit(Snapshot([201, 202]), Options(), lookup);

        // assert
        cards.Select(card => card.TmdbId).ShouldBe([201, 202]);
        liveLookups.ShouldBe([202]);
    }

    private static OutsideLibraryRecommendationSnapshot Snapshot(int[] tmdbIds) =>
        new(
            [.. tmdbIds.SelectMany(id => (OutsideLibraryRecommendationContribution[])
            [
                Contribution(id * 10 + 1, id),
                Contribution(id * 10 + 2, id),
            ])],
            []);

    private static OutsideLibraryRecommendationContribution Contribution(int sourceId, int tmdbId) =>
        new(
            new MovieId(sourceId),
            $"Seed {sourceId}",
            Review.Liked,
            IsWatched: false,
            IsInWatchlist: false,
            tmdbId,
            $"Candidate {tmdbId}",
            2001,
            null);

    private static RecommendationOptions Options() =>
        new() { DiscoveryWeightLiked = 2, DiscoveryWeightWatched = 1 };

    private static CandidateImdbEvidence CompleteEvidence(int? collectionId) =>
        new("tt0111161", collectionId, 8.0m, 5000, CandidateEvidenceOutcome.Complete, Now.AddDays(30));

    private static CandidateImdbEvidence Expired() =>
        new("tt0111161", null, 8.0m, 5000, CandidateEvidenceOutcome.Complete, Now.AddDays(-1));

    private static CandidateImdbEvidence Fresh() =>
        new("tt0111161", null, 8.0m, 5000, CandidateEvidenceOutcome.Complete, Now.AddDays(30));

    private static CandidateImdbEvidence Baseline() =>
        new("tt0000001", 12, 8.0m, 5000, CandidateEvidenceOutcome.Complete, Now.AddDays(30));

    private static CandidateImdbEvidence FresherSameExpiry() =>
        new("tt0000002", 99, 9.0m, 9000, CandidateEvidenceOutcome.Complete, Now.AddDays(30));
}
