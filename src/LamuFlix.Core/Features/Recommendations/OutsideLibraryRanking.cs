using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;

namespace LamuFlix.Core.Features.Recommendations;

internal sealed record OutsideLibraryEligibleContribution(
    int SourceMovieId,
    bool IsMarkedSeed,
    string SeedTitle,
    long Weight,
    int TmdbId,
    string CandidateTitle,
    int? CandidateReleaseYear,
    string? CandidatePosterPath);

internal sealed record OutsideLibraryRankedCandidate(
    int TmdbId,
    long Score,
    int SeedCount,
    OutsideLibraryRecommendation Card);

public static class OutsideLibraryRanking
{
    private const int MaxCards = 20;

    internal static IReadOnlyList<OutsideLibraryRecommendation> Rank(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options) =>
        [.. Ranked(snapshot, options)
            .Take(MaxCards)
            .Select(candidate => candidate.Card)];

    public static IReadOnlyList<OutsideLibraryRecommendation> RankAdmitted(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        IReadOnlyDictionary<int, CandidateImdbEvidence> evidenceByTmdbId,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(evidenceByTmdbId);

        return OutsideLibraryCollectionSelection.Admit(
            snapshot,
            options,
            new OutsideLibraryEvidenceLookup(
                evidenceByTmdbId,
                (timeProvider ?? TimeProvider.System).GetUtcNow()));
    }

    public static async Task<IReadOnlyList<OutsideLibraryRecommendation>> RankAdmittedAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        IReadOnlyDictionary<int, CandidateImdbEvidence> evidenceByTmdbId,
        Func<int, CancellationToken, ValueTask<CandidateImdbEvidence?>>? resolveEvidenceAsync,
        CancellationToken ct,
        TimeProvider? timeProvider = null,
        IReadOnlyDictionary<int, CandidateImdbEvidence>? fresherEvidence = null,
        Action<OutsideLibraryVerdict>? recordVerdict = null)
    {
        ArgumentNullException.ThrowIfNull(evidenceByTmdbId);

        return await OutsideLibraryCollectionSelection.AdmitAsync(
            snapshot,
            options,
            new OutsideLibraryEvidenceLookup(
                evidenceByTmdbId,
                (timeProvider ?? TimeProvider.System).GetUtcNow(),
                fresherEvidence: fresherEvidence,
                resolveEvidenceAsync: resolveEvidenceAsync),
            ct,
            recordVerdict);
    }

    internal static IOrderedEnumerable<OutsideLibraryRankedCandidate> Ranked(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options) =>
        Ordered(RankAll(snapshot, options));

    internal static IReadOnlyList<OutsideLibraryRankedCandidate> RankAll(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);

        var libraryIndex = new OutsideLibraryLibraryIndex(snapshot.Library);
        var eligible = Eligible(snapshot, options, libraryIndex);
        var results = new List<OutsideLibraryRankedCandidate>();
        foreach (var group in eligible.GroupBy(contribution => contribution.TmdbId))
        {
            OutsideLibraryEligibleContribution[] contributors = [.. group];
            var canonical = Canonical(contributors);
            if (libraryIndex.Contains(canonical.TmdbId, canonical.CandidateTitle, canonical.CandidateReleaseYear))
            {
                continue;
            }

            var seeds = ByPreference(contributors)
                .DistinctBy(contribution => (contribution.IsMarkedSeed, contribution.SourceMovieId))
                .ToArray();
            if (seeds.Length < 1)
            {
                continue;
            }

            var reason = OutsideLibraryReasonFormatter.Format(
                [.. seeds.Take(2).Select(seed => seed.SeedTitle)]);
            var card = new OutsideLibraryRecommendation(
                canonical.TmdbId,
                SimilarityScorer.SanitizeDisplayText(canonical.CandidateTitle),
                canonical.CandidateReleaseYear,
                canonical.CandidatePosterPath,
                reason,
                [.. seeds.Select(seed => new OutsideLibrarySeed(
                    seed.IsMarkedSeed ? $"tmdb:{seed.SourceMovieId}" : $"movie:{seed.SourceMovieId}",
                    seed.SeedTitle))]);
            results.Add(new OutsideLibraryRankedCandidate(
                canonical.TmdbId,
                seeds.Sum(seed => seed.Weight),
                seeds.Length,
                card));
        }

        return results;
    }

    private static IOrderedEnumerable<OutsideLibraryRankedCandidate> Ordered(
        IEnumerable<OutsideLibraryRankedCandidate> candidates) =>
        candidates
            .OrderByDescending(candidate => candidate.SeedCount >= 2)
            .ThenByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.TmdbId);

    private static List<OutsideLibraryEligibleContribution> Eligible(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions options,
        OutsideLibraryLibraryIndex libraryIndex)
    {
        var eligible = new List<OutsideLibraryEligibleContribution>(snapshot.Contributions.Count);
        var seen = new HashSet<(bool IsMarked, int SourceId, int TmdbId)>();

        foreach (var contribution in snapshot.Contributions)
        {
            AddIfEligible(eligible, seen, libraryIndex, contribution, options);
        }

        return eligible;
    }

    private static void AddIfEligible(
        List<OutsideLibraryEligibleContribution> eligible,
        HashSet<(bool IsMarked, int SourceId, int TmdbId)> seen,
        OutsideLibraryLibraryIndex libraryIndex,
        OutsideLibraryRecommendationContribution contribution,
        RecommendationOptions options)
    {
        var built = TryBuildContribution(contribution, options, libraryIndex, seen);
        if (built is null)
        {
            return;
        }

        eligible.Add(built);
    }

    private static OutsideLibraryEligibleContribution? TryBuildContribution(
        OutsideLibraryRecommendationContribution contribution,
        RecommendationOptions options,
        OutsideLibraryLibraryIndex libraryIndex,
        HashSet<(bool IsMarked, int SourceId, int TmdbId)> seen)
    {
        var marked = contribution.MarkedSeed;
        var weight = ContributionWeight(contribution, marked, libraryIndex, options);
        if (weight is null || string.IsNullOrWhiteSpace(contribution.CandidateTitle))
        {
            return null;
        }

        return TryDedupe(contribution, marked, weight.Value, contribution.CandidateTitle, seen);
    }

    private static OutsideLibraryEligibleContribution? TryDedupe(
        OutsideLibraryRecommendationContribution contribution,
        OutsideLibraryMarkedSeed? marked,
        long weight,
        string candidateTitle,
        HashSet<(bool IsMarked, int SourceId, int TmdbId)> seen)
    {
        var isMarked = marked is not null;
        var sourceId = marked?.MarkedTmdbId ?? contribution.SourceMovieId.Value;
        if (!seen.Add((isMarked, sourceId, contribution.TmdbId)))
        {
            return null;
        }

        return new OutsideLibraryEligibleContribution(
            sourceId,
            isMarked,
            marked?.Title ?? contribution.SeedTitle,
            weight,
            contribution.TmdbId,
            candidateTitle,
            contribution.CandidateReleaseYear,
            contribution.CandidatePosterPath);
    }

    private static long? ContributionWeight(
        OutsideLibraryRecommendationContribution contribution,
        OutsideLibraryMarkedSeed? marked,
        OutsideLibraryLibraryIndex libraryIndex,
        RecommendationOptions options)
    {
        if (marked is not null)
        {
            return MarkedContributionWeight(marked, libraryIndex, options);
        }

        if (IsSuppressed(contribution))
        {
            return null;
        }

        var weight = WeightFor(contribution, options);
        return weight <= 0 ? null : weight;
    }

    private static long? MarkedContributionWeight(
        OutsideLibraryMarkedSeed marked,
        OutsideLibraryLibraryIndex libraryIndex,
        RecommendationOptions options)
    {
        if (libraryIndex.HasTmdbId(marked.MarkedTmdbId) || !IsMarkedSeedEligible(marked.Choice))
        {
            return null;
        }

        return MarkedWeight(marked.Choice, options);
    }

    public static bool IsMarkedSeedEligible(OutsideLibraryChoice? choice) =>
        choice is not null
        && (IsLiked(choice) || IsWatched(choice));

    private static long MarkedWeight(OutsideLibraryChoice choice, RecommendationOptions options) =>
        IsLiked(choice)
            ? options.DiscoveryWeightLiked
            : options.DiscoveryWeightWatched;

    private static bool IsLiked(OutsideLibraryChoice choice) =>
        string.Equals(
            choice.StoredValue,
            OutsideLibraryChoice.Liked.StoredValue,
            StringComparison.Ordinal);

    private static bool IsWatched(OutsideLibraryChoice choice) =>
        string.Equals(
            choice.StoredValue,
            OutsideLibraryChoice.Watched.StoredValue,
            StringComparison.Ordinal);

    private static bool IsSuppressed(OutsideLibraryRecommendationContribution contribution) =>
        contribution.Review.IsDisliked
            || (contribution.IsInWatchlist
                && !contribution.IsWatched
                && !contribution.Review.IsLiked);

    private static long WeightFor(
        OutsideLibraryRecommendationContribution contribution,
        RecommendationOptions options) =>
        contribution.Review.IsLiked
            ? options.DiscoveryWeightLiked
            : contribution.IsWatched ? options.DiscoveryWeightWatched : 0;

    private static IOrderedEnumerable<OutsideLibraryEligibleContribution> ByPreference(
        IEnumerable<OutsideLibraryEligibleContribution> contributors) =>
        contributors
            .OrderByDescending(contribution => contribution.Weight)
            .ThenBy(contribution => contribution.IsMarkedSeed)
            .ThenBy(contribution => contribution.SourceMovieId);

    private static OutsideLibraryEligibleContribution Canonical(
        IReadOnlyList<OutsideLibraryEligibleContribution> contributors) =>
        ByPreference(contributors).First();

}
