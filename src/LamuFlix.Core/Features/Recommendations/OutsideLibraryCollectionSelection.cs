using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record OutsideLibraryBatchSelection(
    int ServedBatch,
    IReadOnlyList<OutsideLibraryRecommendation> Cards);

public static class OutsideLibraryCollectionSelection
{
    public const int MaxAdmitted = 20;

    public static OutsideLibraryBatchSelection Select(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence,
        int requestedBatch)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(evidence);
        ValidateRequestedBatch(requestedBatch);

        var batches = new List<BatchAdmission>();
        using var candidates = OutsideLibraryRanking.Ranked(snapshot, options).GetEnumerator();

        while (candidates.MoveNext())
        {
            var candidate = candidates.Current;
            var resolved = Resolve(evidence, candidate.TmdbId);
            if (!IsAdmitted(resolved))
            {
                continue;
            }

            Place(batches, candidate.Card, CollectionOf(resolved));
            if (IsSaturated(batches, requestedBatch))
            {
                break;
            }
        }

        return Serve(batches, requestedBatch);
    }

    public static async Task<OutsideLibraryBatchSelection> SelectAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence,
        int requestedBatch,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(evidence);
        ValidateRequestedBatch(requestedBatch);

        var batches = new List<BatchAdmission>();
        using var candidates = OutsideLibraryRanking.Ranked(snapshot, options).GetEnumerator();

        while (candidates.MoveNext())
        {
            ct.ThrowIfCancellationRequested();
            var candidate = candidates.Current;
            var resolved = await evidence.ResolveAsync(candidate.TmdbId, ct);
            var verdict = OutsideLibraryEligibility.Evaluate(resolved);
            recordVerdict?.Invoke(verdict);
            if (verdict != OutsideLibraryVerdict.Admit)
            {
                continue;
            }

            Place(batches, candidate.Card, CollectionOf(resolved));
            if (IsSaturated(batches, requestedBatch))
            {
                break;
            }
        }

        return Serve(batches, requestedBatch);
    }

    public static OutsideLibraryBatchSelection SelectRanked(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        int requestedBatch)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ValidateRequestedBatch(requestedBatch);

        var batches = new List<BatchAdmission>();
        foreach (var candidate in OutsideLibraryRanking.Ranked(snapshot, options))
        {
            var batchIndex = batches.Count;
            if (batchIndex == 0 || batches[batchIndex - 1].Count == MaxAdmitted)
            {
                batches.Add(new BatchAdmission());
            }

            batches[^1].Add(candidate.Card, null);
        }

        return Serve(batches, requestedBatch);
    }

    public static IReadOnlyList<OutsideLibraryRecommendation> Admit(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence) =>
        Select(snapshot, options, evidence, 1).Cards;

    public static async Task<IReadOnlyList<OutsideLibraryRecommendation>> AdmitAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict = null) =>
        (await SelectAsync(snapshot, options, evidence, 1, ct, recordVerdict)).Cards;

    private static CandidateImdbEvidence? Resolve(
        OutsideLibraryEvidenceLookup evidence,
        int tmdbId) =>
        evidence.Peek(tmdbId) ?? evidence.Resolve(tmdbId);

    private static bool IsAdmitted(CandidateImdbEvidence? evidence) =>
        OutsideLibraryEligibility.Evaluate(evidence) == OutsideLibraryVerdict.Admit;

    private static int? CollectionOf(CandidateImdbEvidence? evidence) =>
        evidence?.CollectionId is { } id && id > 0 ? id : null;

    private static void Place(
        List<BatchAdmission> batches,
        OutsideLibraryRecommendation card,
        int? collectionId)
    {
        foreach (var batch in batches)
        {
            if (batch.Accepts(collectionId))
            {
                batch.Add(card, collectionId);
                return;
            }
        }

        var created = new BatchAdmission();
        created.Add(card, collectionId);
        batches.Add(created);
    }

    private static bool IsSaturated(
        IReadOnlyList<BatchAdmission> batches,
        int requestedBatch) =>
        requestedBatch > 0
        && requestedBatch <= batches.Count
        && batches[requestedBatch - 1].Count == MaxAdmitted;

    private static OutsideLibraryBatchSelection Serve(
        IReadOnlyList<BatchAdmission> batches,
        int requestedBatch)
    {
        if (batches.Count == 0)
        {
            return new OutsideLibraryBatchSelection(1, []);
        }

        var served = requestedBatch > 0 && requestedBatch <= batches.Count && batches[requestedBatch - 1].Count > 0
            ? requestedBatch
            : 1;
        return new OutsideLibraryBatchSelection(served, batches[served - 1].Cards);
    }

    private static void ValidateRequestedBatch(int requestedBatch)
    {
        if (requestedBatch < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedBatch),
                requestedBatch,
                "The requested batch must be positive.");
        }
    }

    private sealed class BatchAdmission
    {
        private readonly List<OutsideLibraryRecommendation> cards = [];
        private readonly HashSet<int> collections = [];

        internal int Count => cards.Count;

        internal IReadOnlyList<OutsideLibraryRecommendation> Cards => cards;

        internal bool Accepts(int? collectionId) =>
            cards.Count < MaxAdmitted
            && (collectionId is null || !collections.Contains(collectionId.Value));

        internal void Add(OutsideLibraryRecommendation card, int? collectionId)
        {
            cards.Add(card);
            if (collectionId is { } represented)
            {
                collections.Add(represented);
            }
        }
    }
}
