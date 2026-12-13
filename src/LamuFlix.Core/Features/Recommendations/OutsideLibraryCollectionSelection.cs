using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;

namespace LamuFlix.Core.Features.Recommendations;

public static class OutsideLibraryCollectionSelection
{
    public const int MaxAdmitted = 20;

    private static IReadOnlyList<OutsideLibraryRecommendation> SelectWholeList(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(evidence);

        var selected = new List<OutsideLibraryRecommendation>();
        var represented = new HashSet<int>();
        foreach (var candidate in OutsideLibraryRanking.Ranked(snapshot, options))
        {
            var peeked = evidence.Peek(candidate.TmdbId);
            if (IsKnownDuplicate(peeked, represented))
            {
                continue;
            }

            var resolved = peeked ?? evidence.Resolve(candidate.TmdbId);
            if (IsAdmitted(resolved))
            {
                _ = TryRepresent(candidate.Card, CollectionOf(resolved), represented, selected);
            }
        }

        return selected;
    }

    private static async Task<IReadOnlyList<OutsideLibraryRecommendation>> SelectWholeListAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(evidence);

        var selected = new List<OutsideLibraryRecommendation>();
        var represented = new HashSet<int>();
        foreach (var candidate in OutsideLibraryRanking.Ranked(snapshot, options))
        {
            ct.ThrowIfCancellationRequested();
            if (IsKnownDuplicate(evidence.Peek(candidate.TmdbId), represented))
            {
                continue;
            }

            var resolved = await evidence.ResolveAsync(candidate.TmdbId, ct);
            var verdict = OutsideLibraryEligibility.Evaluate(resolved);
            recordVerdict?.Invoke(verdict);
            if (verdict == OutsideLibraryVerdict.Admit)
            {
                _ = TryRepresent(candidate.Card, CollectionOf(resolved), represented, selected);
            }
        }

        return selected;
    }

    public static IReadOnlyList<OutsideLibraryRecommendation> SelectRankedWholeList(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);

        return [.. OutsideLibraryRanking.Ranked(snapshot, options)
            .Select(candidate => candidate.Card)];
    }

    public static IReadOnlyList<OutsideLibraryRecommendation> Admit(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence) =>
        SelectWholeList(snapshot, options, evidence);

    public static Task<IReadOnlyList<OutsideLibraryRecommendation>> AdmitAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryEvidenceLookup evidence,
        CancellationToken ct,
        Action<OutsideLibraryVerdict>? recordVerdict = null) =>
        SelectWholeListAsync(snapshot, options, evidence, ct, recordVerdict);

    private static bool IsKnownDuplicate(CandidateImdbEvidence? peeked, HashSet<int> represented) =>
        peeked is not null
        && IsAdmitted(peeked)
        && CollectionOf(peeked) is { } collectionId
        && represented.Contains(collectionId);

    private static bool IsAdmitted(CandidateImdbEvidence? evidence) =>
        OutsideLibraryEligibility.Evaluate(evidence) == OutsideLibraryVerdict.Admit;

    private static int? CollectionOf(CandidateImdbEvidence? evidence) =>
        evidence?.CollectionId is { } id && id > 0 ? id : null;

    private static bool TryRepresent(
        OutsideLibraryRecommendation card,
        int? collectionId,
        HashSet<int> represented,
        List<OutsideLibraryRecommendation> selected)
    {
        if (collectionId is { } representedId && !represented.Add(representedId))
        {
            return false;
        }

        selected.Add(card);
        return true;
    }
}
