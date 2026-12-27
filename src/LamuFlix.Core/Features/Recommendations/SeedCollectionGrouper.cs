using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public static class SeedCollectionGrouper
{
    public const int MaximumBlockSize = 10;

    public static ImmutableList<MovieId> Group(
        IReadOnlyList<MmrCandidate> candidates,
        ImmutableList<MovieId> mmrOrder,
        MovieFeatures seedFeatures,
        int take,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts)
    {
        ValidateArguments(candidates, mmrOrder, seedFeatures, take, options, genreWeights, keywordCounts);
        if (seedFeatures.CollectionId is not { } collectionId)
        {
            return mmrOrder;
        }

        var matches = MatchingCandidates(candidates, collectionId);
        if (matches.Count == 0)
        {
            return mmrOrder;
        }

        var state = new RecommendationRequestState(options, genreWeights, keywordCounts, CrowdScoring.Disabled);
        return GroupMatches(matches, mmrOrder, state.PrepareSeed(seedFeatures), take, state);
    }

    internal static ImmutableList<MovieId> GroupWithState(
        IReadOnlyList<MmrCandidate> candidates,
        ImmutableList<MovieId> mmrOrder,
        MovieFeatures seedFeatures,
        int take,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        PerSeedScoringContext context,
        PreparedMovie seedPrepared)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(seedPrepared);
        ValidateArguments(candidates, mmrOrder, seedFeatures, take, options, genreWeights, keywordCounts);
        if (seedFeatures.CollectionId is not { } collectionId)
        {
            return mmrOrder;
        }

        var matches = MatchingCandidates(candidates, collectionId);
        if (matches.Count == 0)
        {
            return mmrOrder;
        }

        var state = context.GetState(options);
        return GroupMatches(matches, mmrOrder, seedPrepared, take, state);
    }

    private static void ValidateArguments(
        IReadOnlyList<MmrCandidate> candidates,
        ImmutableList<MovieId> mmrOrder,
        MovieFeatures seedFeatures,
        int take,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(mmrOrder);
        ArgumentNullException.ThrowIfNull(seedFeatures);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordCounts);

        if (take < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(take), take, "Take cannot be negative.");
        }
    }

    private static ImmutableList<MovieId> GroupMatches(
        List<MmrCandidate> matches,
        ImmutableList<MovieId> mmrOrder,
        PreparedMovie seed,
        int take,
        RecommendationRequestState state)
    {
        var blockSize = Math.Min(Math.Min(MaximumBlockSize, take), matches.Count);
        var block = Rank(seed, matches, state, blockSize);
        if (block.Count == 0)
        {
            return mmrOrder;
        }

        return Compose(block, mmrOrder, take);
    }

    private static List<MmrCandidate> MatchingCandidates(
        IReadOnlyList<MmrCandidate> candidates,
        int collectionId)
    {
        var matches = new List<MmrCandidate>();

        foreach (var candidate in candidates)
        {
            if (candidate.Features.CollectionId == collectionId)
            {
                matches.Add(candidate);
            }
        }

        return matches;
    }

    private static List<MovieId> Rank(
        PreparedMovie seed,
        List<MmrCandidate> matches,
        RecommendationRequestState state,
        int blockSize)
    {
        var ranked = new List<(MovieId MovieId, double Score)>(matches.Count);

        foreach (var candidate in matches)
        {
            var prepared = state.GetOrPrepareLibrary(candidate.MovieId, candidate.Features);
            var score = state.ScoreValues(seed, prepared, state.NoCrowdContext).Score;
            ranked.Add((candidate.MovieId, score));
        }

        ranked.Sort(CompareRanked);

        var block = new List<MovieId>(blockSize);
        for (var index = 0; index < blockSize; index++)
        {
            block.Add(ranked[index].MovieId);
        }

        return block;
    }

    private static int CompareRanked((MovieId MovieId, double Score) first, (MovieId MovieId, double Score) second)
    {
        var byScore = second.Score.CompareTo(first.Score);
        return byScore != 0 ? byScore : first.MovieId.Value.CompareTo(second.MovieId.Value);
    }

    private static ImmutableList<MovieId> Compose(
        List<MovieId> block,
        ImmutableList<MovieId> mmrOrder,
        int take)
    {
        var builder = ImmutableList.CreateBuilder<MovieId>();
        var seen = new HashSet<MovieId>();

        foreach (var movieId in block)
        {
            AppendUnique(builder, seen, movieId, take);
        }

        foreach (var movieId in mmrOrder)
        {
            AppendUnique(builder, seen, movieId, take);
        }

        return builder.ToImmutable();
    }

    private static void AppendUnique(
        ImmutableList<MovieId>.Builder builder,
        HashSet<MovieId> seen,
        MovieId movieId,
        int take)
    {
        if (builder.Count >= take)
        {
            return;
        }

        if (seen.Add(movieId))
        {
            builder.Add(movieId);
        }
    }
}
