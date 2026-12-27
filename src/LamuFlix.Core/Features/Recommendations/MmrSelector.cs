using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public static class MmrSelector
{
    public static ImmutableList<MovieId> Select(
        IReadOnlyList<MmrCandidate> candidates,
        int take,
        double lambda,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        int maxPerBestSeed = int.MaxValue,
        int maxPerCollection = int.MaxValue) =>
        SelectCore(candidates, take, lambda, options, genreWeights, keywordCounts, maxPerBestSeed, maxPerCollection, null);

    internal static ImmutableList<MovieId> SelectWithState(
        IReadOnlyList<MmrCandidate> candidates,
        int take,
        double lambda,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        int maxPerBestSeed,
        int maxPerCollection,
        PerSeedScoringContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SelectCore(candidates, take, lambda, options, genreWeights, keywordCounts, maxPerBestSeed, maxPerCollection, context);
    }

    private static ImmutableList<MovieId> SelectCore(
        IReadOnlyList<MmrCandidate> candidates,
        int take,
        double lambda,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        int maxPerBestSeed,
        int maxPerCollection,
        PerSeedScoringContext? context)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordCounts);

        ValidateWeights(options.Weights);
        ValidateLambda(lambda);
        ValidateTake(take);
        ValidateCap(maxPerBestSeed, nameof(maxPerBestSeed));
        ValidateCap(maxPerCollection, nameof(maxPerCollection));
        ValidateCandidates(candidates);

        if (candidates.Count == 0 || take == 0)
        {
            return ImmutableList<MovieId>.Empty;
        }

        var count = Math.Min(take, candidates.Count);
        var state = count > 1 ? ResolveState(options, genreWeights, keywordCounts, context) : null;
        return SelectOrdered(candidates, count, lambda, maxPerBestSeed, maxPerCollection, state);
    }

    private static RecommendationRequestState ResolveState(
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        PerSeedScoringContext? context) =>
        context is null
            ? new RecommendationRequestState(options, genreWeights, keywordCounts, CrowdScoring.Disabled)
            : context.GetState(options);

    private static ImmutableList<MovieId> SelectOrdered(
        IReadOnlyList<MmrCandidate> candidates,
        int count,
        double lambda,
        int maxPerBestSeed,
        int maxPerCollection,
        RecommendationRequestState? state)
    {
        var selected = new bool[candidates.Count];
        var maximumRedundancy = new double[candidates.Count];
        var comparedPicks = new int[candidates.Count];
        var picks = new List<PreparedMovie>(count);
        var seedCounts = new Dictionary<MovieId, int>();
        var collectionCounts = new Dictionary<int, int>();
        var builder = ImmutableList.CreateBuilder<MovieId>();

        while (builder.Count < count)
        {
            var chosen = ChooseNext(
                candidates,
                selected,
                maximumRedundancy,
                comparedPicks,
                picks,
                lambda,
                seedCounts,
                collectionCounts,
                maxPerBestSeed,
                maxPerCollection,
                state);
            if (chosen < 0)
            {
                break;
            }

            TakeCandidate(candidates[chosen], chosen, selected, picks, seedCounts, collectionCounts, builder, state);
        }

        return builder.ToImmutable();
    }

    private static void TakeCandidate(
        MmrCandidate candidate,
        int index,
        bool[] selected,
        List<PreparedMovie> picks,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        ImmutableList<MovieId>.Builder builder,
        RecommendationRequestState? state)
    {
        selected[index] = true;
        builder.Add(candidate.MovieId);
        if (state is not null)
        {
            picks.Add(state.GetOrPrepareLibrary(candidate.MovieId, candidate.Features));
        }

        if (candidate.BestSeedId is { } seedId)
        {
            seedCounts[seedId] = seedCounts.GetValueOrDefault(seedId) + 1;
        }

        if (candidate.Features.CollectionId is { } collectionId)
        {
            collectionCounts[collectionId] = collectionCounts.GetValueOrDefault(collectionId) + 1;
        }
    }

    private static int ChooseNext(
        IReadOnlyList<MmrCandidate> candidates,
        bool[] selected,
        double[] maximumRedundancy,
        int[] comparedPicks,
        List<PreparedMovie> picks,
        double lambda,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        int maxPerBestSeed,
        int maxPerCollection,
        RecommendationRequestState? state)
    {
        DiscardCapped(candidates, selected, seedCounts, collectionCounts, maxPerBestSeed, maxPerCollection);
        var settled = new bool[candidates.Count];
        var bestIndex = -1;
        var bestObjective = 0.0;

        while (true)
        {
            var candidateIndex = FindBestUnsettledUpperBound(candidates, selected, settled, maximumRedundancy, lambda);
            if (candidateIndex < 0)
            {
                break;
            }

            var upperBound = Objective(candidates[candidateIndex].Relevance, maximumRedundancy[candidateIndex], lambda);
            if (bestIndex >= 0 && upperBound < bestObjective)
            {
                break;
            }

            RefreshCandidate(candidateIndex, candidates, maximumRedundancy, comparedPicks, picks, lambda, state);
            var objective = Objective(candidates[candidateIndex].Relevance, maximumRedundancy[candidateIndex], lambda);
            if (ShouldReplace(bestIndex, candidates[candidateIndex], objective, candidates, bestObjective))
            {
                bestIndex = candidateIndex;
                bestObjective = objective;
            }

            settled[candidateIndex] = true;
        }

        return bestIndex;
    }

    private static void DiscardCapped(
        IReadOnlyList<MmrCandidate> candidates,
        bool[] selected,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        int maxPerBestSeed,
        int maxPerCollection)
    {
        for (var index = 0; index < candidates.Count; index++)
        {
            if (!selected[index]
                && IsCapped(candidates[index], seedCounts, collectionCounts, maxPerBestSeed, maxPerCollection))
            {
                selected[index] = true;
            }
        }
    }

    private static int FindBestUnsettledUpperBound(
        IReadOnlyList<MmrCandidate> candidates,
        bool[] selected,
        bool[] settled,
        double[] maximumRedundancy,
        double lambda)
    {
        var bestIndex = -1;
        var bestUpperBound = 0.0;
        for (var index = 0; index < candidates.Count; index++)
        {
            if (selected[index] || settled[index])
            {
                continue;
            }

            var upperBound = Objective(candidates[index].Relevance, maximumRedundancy[index], lambda);
            if (bestIndex < 0 || upperBound > bestUpperBound)
            {
                bestIndex = index;
                bestUpperBound = upperBound;
            }
        }

        return bestIndex;
    }

    private static void RefreshCandidate(
        int index,
        IReadOnlyList<MmrCandidate> candidates,
        double[] maximumRedundancy,
        int[] comparedPicks,
        List<PreparedMovie> picks,
        double lambda,
        RecommendationRequestState? state)
    {
        if (comparedPicks[index] >= picks.Count)
        {
            return;
        }

        if (state is null || lambda.Equals(1.0))
        {
            comparedPicks[index] = picks.Count;
            return;
        }

        var prepared = state.GetOrPrepareLibrary(candidates[index].MovieId, candidates[index].Features);
        for (var pickIndex = comparedPicks[index]; pickIndex < picks.Count; pickIndex++)
        {
            var similarity = state.ScoreValues(prepared, picks[pickIndex], state.NoCrowdContext).Score;
            if (similarity > maximumRedundancy[index])
            {
                maximumRedundancy[index] = similarity;
            }
        }

        comparedPicks[index] = picks.Count;
    }

    private static bool IsCapped(
        MmrCandidate candidate,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        int maxPerBestSeed,
        int maxPerCollection)
    {
        if (candidate.BestSeedId is { } seedId
            && seedCounts.GetValueOrDefault(seedId) >= maxPerBestSeed)
        {
            return true;
        }

        return candidate.Features.CollectionId is { } collectionId
            && collectionCounts.GetValueOrDefault(collectionId) >= maxPerCollection;
    }

    private static double Objective(double relevance, double redundancy, double lambda) =>
        (lambda * relevance) - ((1.0 - lambda) * redundancy);

    private static bool ShouldReplace(
        int bestIndex,
        MmrCandidate candidate,
        double objective,
        IReadOnlyList<MmrCandidate> candidates,
        double bestObjective) =>
        bestIndex < 0 || IsBetter(candidate, objective, candidates[bestIndex], bestObjective);

    private static bool IsBetter(
        MmrCandidate candidate,
        double objective,
        MmrCandidate bestCandidate,
        double bestObjective) =>
        objective > bestObjective
        // ReSharper disable once CompareOfFloatsByEqualityOperator // exact objective equality drives the spec-mandated ID tie-break; no epsilon
        || (objective == bestObjective && candidate.MovieId.Value < bestCandidate.MovieId.Value);

    private static void ValidateCandidates(IReadOnlyList<MmrCandidate> candidates)
    {
        var seen = new HashSet<MovieId>();

        for (var index = 0; index < candidates.Count; index++)
        {
            ValidateCandidate(candidates[index], seen, nameof(candidates));
        }
    }

    private static void ValidateCandidate(MmrCandidate? candidate, HashSet<MovieId> seen, string paramName)
    {
        if (candidate is null)
        {
            throw new ArgumentException("Candidates cannot contain null entries.", paramName);
        }

        if (candidate.MovieId is null)
        {
            throw new ArgumentException("Candidate movie ids cannot be null.", paramName);
        }

        if (candidate.Features is null)
        {
            throw new ArgumentException("Candidate features cannot be null.", paramName);
        }

        ValidateRelevance(candidate.Relevance, paramName);

        if (!seen.Add(candidate.MovieId))
        {
            throw new ArgumentException("Candidate movie ids must be unique.", paramName);
        }
    }

    private static void ValidateRelevance(double relevance, string paramName)
    {
        if (!double.IsFinite(relevance) || relevance < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                relevance,
                "Candidate relevance must be non-negative and finite.");
        }
    }

    private static void ValidateLambda(double lambda)
    {
        if (!double.IsFinite(lambda) || lambda < 0.0 || lambda > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lambda),
                lambda,
                "Lambda must be finite and within the inclusive range [0, 1].");
        }
    }

    private static void ValidateTake(int take)
    {
        if (take < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(take),
                take,
                "Take cannot be negative.");
        }
    }

    private static void ValidateCap(int cap, string paramName)
    {
        if (cap < 1)
        {
            throw new ArgumentOutOfRangeException(paramName, cap, "Caps must be greater than zero.");
        }
    }

    private static void ValidateWeights(SimilarityWeights weights)
    {
        ValidateWeight(weights.Collection, nameof(weights));
        ValidateWeight(weights.Director, nameof(weights));
        ValidateWeight(weights.Themes, nameof(weights));
        ValidateWeight(weights.Plot, nameof(weights));
        ValidateWeight(weights.Cast, nameof(weights));
        ValidateWeight(weights.Genres, nameof(weights));
    }

    private static void ValidateWeight(double weight, string paramName)
    {
        if (weight < 0.0 || !double.IsFinite(weight))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                weight,
                "Similarity weights must be non-negative and finite.");
        }
    }
}
