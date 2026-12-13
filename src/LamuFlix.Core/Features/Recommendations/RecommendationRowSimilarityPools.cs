using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

namespace LamuFlix.Core.Features.Recommendations;

// ReSharper disable NotAccessedPositionalProperty.Global // Public pool contract consumed by the handler and tests
public sealed record RecommendationSimilarityPool(
    RecommendationLibraryEntry Seed,
    ImmutableList<RecommendedMovie> RawHits,
    RecommendationCandidateRow? Candidate);
// ReSharper restore NotAccessedPositionalProperty.Global

public static class RecommendationRowSimilarityPools
{
    private const int RawHitTake = 50;

    public static RecommendationSimilarityPool BuildForSeed(
        RecommendationLibraryEntry seed,
        IReadOnlyList<RecommendationLibraryEntry> entries,
        PerSeedRecommendationScorer scorer,
        PerSeedScoringContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(scorer);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var rawHits = scorer.ScoreSeed(seed.Features, entries, seed.Id, RawHitTake, context, cancellationToken);

        return new RecommendationSimilarityPool(seed, rawHits, BuildCandidate(seed, rawHits));
    }

    public static IReadOnlyList<RecommendationSimilarityPool> BuildForSeeds(
        IReadOnlyList<RecommendationLibraryEntry> seeds,
        IReadOnlyList<RecommendationLibraryEntry> entries,
        PerSeedRecommendationScorer scorer,
        PerSeedScoringContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seeds);

        var pools = new List<RecommendationSimilarityPool>(seeds.Count);
        foreach (var seed in seeds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pools.Add(BuildForSeed(seed, entries, scorer, context, cancellationToken));
        }

        return pools;
    }

    public static RecommendationCandidateRow? BuildCandidate(
        RecommendationLibraryEntry seed,
        IReadOnlyList<RecommendedMovie> rawHits)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(rawHits);

        var eligible = rawHits
            .Where(hit => hit.Summary.Id != seed.Id && !hit.Summary.Review.IsDisliked)
            .ToList();
        var ordered = eligible.Where(hit => !hit.Summary.IsWatched)
            .Concat(eligible.Where(hit => hit.Summary.IsWatched))
            .ToList();

        if (ordered.Count == 0)
        {
            return null;
        }

        IReadOnlyList<RecommendationRowItem> items =
            [.. ordered.Select(hit => new RecommendationRowItem(
                hit.Summary,
                hit.Evidence.Count > 0 ? hit.Evidence[0].Text : null,
                hit.Score))];

        return new RecommendationCandidateRow(
            RecommendationRowKind.BecauseYouLiked,
            new RecommendationRowSubject(seed.Id.Value, seed.Summary.Title),
            null,
            items);
    }

    public static bool HasUnwatchedHit(RecommendationCandidateRow candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        return candidate.Items.Any(item => !item.Movie.IsWatched);
    }
}
