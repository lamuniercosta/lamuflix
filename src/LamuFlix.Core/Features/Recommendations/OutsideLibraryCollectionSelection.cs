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
        var retained = new List<PendingAdmission>();
        using var candidates = OutsideLibraryRanking.Ranked(snapshot, options).GetEnumerator();

        FillFirstBatch(candidates, evidence, batches, retained);

        if (IsSaturated(batches, requestedBatch))
        {
            return Serve(batches, requestedBatch);
        }

        if (PlaceRetained(batches, retained, requestedBatch))
        {
            return Serve(batches, requestedBatch);
        }

        PlaceSuffix(candidates, evidence, batches, requestedBatch);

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
        var retained = new List<PendingAdmission>();
        using var candidates = OutsideLibraryRanking.Ranked(snapshot, options).GetEnumerator();

        await FillFirstBatchAsync(candidates, evidence, batches, retained, ct, recordVerdict);

        if (IsSaturated(batches, requestedBatch))
        {
            return Serve(batches, requestedBatch);
        }

        if (!PlaceRetained(batches, retained, requestedBatch, ct))
        {
            _ = await PlaceSuffixAsync(
                candidates,
                batches,
                evidence,
                requestedBatch,
                ct,
                recordVerdict);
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

    private static void FillFirstBatch(
        IEnumerator<OutsideLibraryRankedCandidate> candidates,
        OutsideLibraryEvidenceLookup evidence,
        List<BatchAdmission> batches,
        List<PendingAdmission> retained)
    {
        while (candidates.MoveNext())
        {
            var candidate = candidates.Current;
            if (!TryStageFirst(candidate, evidence, batches, retained))
            {
                break;
            }
        }
    }

    private static bool TryStageFirst(
        OutsideLibraryRankedCandidate candidate,
        OutsideLibraryEvidenceLookup evidence,
        List<BatchAdmission> batches,
        List<PendingAdmission> retained)
    {
        var resolved = Resolve(evidence, candidate.TmdbId);
        if (!IsAdmitted(resolved))
        {
            return true;
        }

        var collectionId = CollectionOf(resolved);
        if (IsRepresented(batches, 0, collectionId))
        {
            retained.Add(new PendingAdmission(candidate.Card, collectionId));
            return true;
        }

        Place(batches, candidate.Card, collectionId);
        return !IsFull(batches, 0);
    }

    private static async Task FillFirstBatchAsync(
        IEnumerator<OutsideLibraryRankedCandidate> candidates,
        OutsideLibraryEvidenceLookup evidence,
        List<BatchAdmission> batches,
        List<PendingAdmission> retained,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict)
    {
        while (candidates.MoveNext())
        {
            ct.ThrowIfCancellationRequested();
            var candidate = candidates.Current;
            var resolved = evidence.Peek(candidate.TmdbId) ?? await evidence.ResolveAsync(candidate.TmdbId, ct);
            recordVerdict?.Invoke(OutsideLibraryEligibility.Evaluate(resolved));
            if (!TryStageFirstResolved(candidate, resolved, batches, retained))
            {
                break;
            }
        }
    }

    private static bool TryStageFirstResolved(
        OutsideLibraryRankedCandidate candidate,
        CandidateImdbEvidence? resolved,
        List<BatchAdmission> batches,
        List<PendingAdmission> retained)
    {
        if (OutsideLibraryEligibility.Evaluate(resolved) != OutsideLibraryVerdict.Admit)
        {
            return true;
        }

        var collectionId = CollectionOf(resolved);
        if (IsRepresented(batches, 0, collectionId))
        {
            retained.Add(new PendingAdmission(candidate.Card, collectionId));
            return true;
        }

        Place(batches, candidate.Card, collectionId);
        return !IsFull(batches, 0);
    }

    private static void PlaceSuffix(
        IEnumerator<OutsideLibraryRankedCandidate> candidates,
        OutsideLibraryEvidenceLookup evidence,
        List<BatchAdmission> batches,
        int requestedBatch)
    {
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
                return;
            }
        }
    }

    private static bool PlaceRetained(
        List<BatchAdmission> batches,
        IReadOnlyList<PendingAdmission> retained,
        int requestedBatch)
    {
        foreach (var pending in retained)
        {
            Place(batches, pending.Card, pending.CollectionId);
            if (IsSaturated(batches, requestedBatch))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PlaceRetained(
        List<BatchAdmission> batches,
        IReadOnlyList<PendingAdmission> retained,
        int requestedBatch,
        CancellationToken ct)
    {
        foreach (var pending in retained)
        {
            ct.ThrowIfCancellationRequested();
            Place(batches, pending.Card, pending.CollectionId);
            if (IsSaturated(batches, requestedBatch))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<bool> PlaceSuffixAsync(
        IEnumerator<OutsideLibraryRankedCandidate> candidates,
        List<BatchAdmission> batches,
        OutsideLibraryEvidenceLookup evidence,
        int requestedBatch,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict)
    {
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
                return true;
            }
        }

        return false;
    }

    private static CandidateImdbEvidence? Resolve(
        OutsideLibraryEvidenceLookup evidence,
        int tmdbId) =>
        evidence.Peek(tmdbId) ?? evidence.Resolve(tmdbId);

    private static bool IsAdmitted(CandidateImdbEvidence? evidence) =>
        OutsideLibraryEligibility.Evaluate(evidence) == OutsideLibraryVerdict.Admit;

    private static int? CollectionOf(CandidateImdbEvidence? evidence) =>
        evidence?.CollectionId is { } id && id > 0 ? id : null;

    private static bool IsRepresented(
        IReadOnlyList<BatchAdmission> batches,
        int batchIndex,
        int? collectionId) =>
        collectionId is { } id
        && batches.Count > batchIndex
        && batches[batchIndex].Contains(id);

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

    private static bool IsFull(
        IReadOnlyList<BatchAdmission> batches,
        int batchIndex) =>
        batches.Count > batchIndex && batches[batchIndex].Count == MaxAdmitted;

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

    private sealed record PendingAdmission(
        OutsideLibraryRecommendation Card,
        int? CollectionId);

    private sealed class BatchAdmission
    {
        private readonly List<OutsideLibraryRecommendation> cards = [];
        private readonly HashSet<int> collections = [];

        internal int Count => cards.Count;

        internal IReadOnlyList<OutsideLibraryRecommendation> Cards => cards;

        internal bool Contains(int collectionId) => collections.Contains(collectionId);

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
