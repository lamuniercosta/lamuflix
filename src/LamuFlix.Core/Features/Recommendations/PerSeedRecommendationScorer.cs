using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record PerSeedScoringContext(
    GenreWeights GenreWeights,
    KeywordCounts KeywordCounts,
    RecommendationProfileInputs ProfileInputs,
    CrowdScoring CrowdScoring);

public sealed class PerSeedRecommendationScorer(
    GenreWeightsCalculator genreWeightsCalculator,
    KeywordWeightsCalculator keywordWeightsCalculator,
    IRecommendationProfileSource profileSource,
    IOptions<RecommendationOptions> options,
    IOptions<TmdbOptions> tmdbOptions)
{
    public async Task<PerSeedScoringContext> LoadContextAsync(
        bool selectedInLoad,
        MovieId selectedMovieId,
        CrowdLinks crowdLinks,
        CancellationToken cancellationToken)
    {
        var genreWeights = await genreWeightsCalculator.GetAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var keywordCounts = await keywordWeightsCalculator.GetAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var profileInputs = await profileSource.GetProfileInputsAsync(
            selectedInLoad ? [] : [selectedMovieId],
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var crowdScoring = CrowdScoring.Resolve(options.Value, tmdbOptions.Value, crowdLinks);

        return new PerSeedScoringContext(genreWeights, keywordCounts, profileInputs, crowdScoring);
    }

    public ImmutableList<RecommendedMovie> ScoreSeed(
        MovieFeatures selectedFeatures,
        IReadOnlyList<RecommendationLibraryEntry> entries,
        MovieId selectedMovieId,
        int take,
        PerSeedScoringContext context,
        CancellationToken cancellationToken)
    {
        var recommendationOptions = options.Value;
        var strongReasonCriteria = new HashSet<string>(
            recommendationOptions.StrongReasonCriteria ?? [],
            System.StringComparer.OrdinalIgnoreCase);

        var scored = Score(
            selectedFeatures,
            entries,
            selectedMovieId,
            strongReasonCriteria,
            context.GenreWeights,
            context.KeywordCounts,
            recommendationOptions,
            context.CrowdScoring,
            cancellationToken);

        var relevanceOffset = BlendScorer.NonNegativeOffset(scored.Select(item => item.Result.Score));
        var aboveBar = scored.Where(item => item.Tier == MatchTier.AboveBar).ToList();
        var strongReason = scored.Where(item => item.Tier == MatchTier.StrongReason).ToList();

        var selectedIds = SelectTier(
            aboveBar,
            take,
            selectedFeatures,
            recommendationOptions,
            context.GenreWeights,
            context.KeywordCounts,
            relevanceOffset);
        var strongReasonBudget = System.Math.Max(0, take - selectedIds.Count);
        var strongReasonIds = SelectTier(
            strongReason,
            strongReasonBudget,
            selectedFeatures,
            recommendationOptions,
            context.GenreWeights,
            context.KeywordCounts,
            relevanceOffset);

        var byId = scored.ToDictionary(item => item.Library.Id);

        return
        [
            .. selectedIds
                .Concat(strongReasonIds)
                .Select(id => byId[id])
                .Select(item => new RecommendedMovie(
                    item.Library.Summary,
                    item.Result.Score,
                    SimilarityScorer.BuildEvidence(item.Result, recommendationOptions))),
        ];
    }

    private static ImmutableList<MovieId> SelectTier(
        IReadOnlyList<ScoredCandidate> tier,
        int budget,
        MovieFeatures selectedFeatures,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        double relevanceOffset)
    {
        if (budget <= 0 || tier.Count == 0)
        {
            return ImmutableList<MovieId>.Empty;
        }

        var mmrCandidates = tier
            .Select(item => new MmrCandidate(
                item.Library.Id,
                item.Result.Score + relevanceOffset,
                item.Features))
            .ToList();
        var mmrOrder = MmrSelector.Select(
            mmrCandidates,
            budget,
            options.MmrLambda,
            options,
            genreWeights,
            keywordCounts);

        return SeedCollectionGrouper.Group(
            mmrCandidates,
            mmrOrder,
            selectedFeatures,
            budget,
            options,
            genreWeights,
            keywordCounts);
    }

    private static List<ScoredCandidate> Score(
        MovieFeatures selectedFeatures,
        IReadOnlyList<RecommendationLibraryEntry> library,
        MovieId selectedMovieId,
        IReadOnlySet<string> strongReasonCriteria,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        RecommendationOptions options,
        CrowdScoring crowdScoring,
        CancellationToken cancellationToken)
    {
        var scored = new List<ScoredCandidate>(library.Count);
        var keywordWeights = SimilarityScorer.PrepareKeywordWeights(options, keywordCounts);
        var scoring = new EntryScoring(selectedFeatures, strongReasonCriteria, genreWeights, keywordWeights, options, crowdScoring);

        foreach (var entry in library)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (scoring.TryScore(entry, selectedMovieId) is { } scoredCandidate)
            {
                scored.Add(scoredCandidate);
            }
        }

        return scored;
    }

    private static MatchTier Classify(
        SimilarityResult similarity,
        double minimumSimilarity,
        IReadOnlySet<string> strongReasonCriteria)
    {
        if (similarity.Score >= minimumSimilarity)
        {
            return MatchTier.AboveBar;
        }

        if (strongReasonCriteria.Count == 0)
        {
            return MatchTier.None;
        }

        foreach (var contribution in similarity.Breakdown)
        {
            if (IsStrongReason(contribution, strongReasonCriteria))
            {
                return MatchTier.StrongReason;
            }
        }

        return MatchTier.None;
    }

    private static bool IsStrongReason(CriterionContribution contribution, IReadOnlySet<string> strongReasonCriteria)
    {
        if (contribution.Weight <= 0.0 || contribution.Value < 1.0)
        {
            return false;
        }

        return strongReasonCriteria.Contains(contribution.Name);
    }

    private enum MatchTier
    {
        None = 0,
        AboveBar = 1,
        StrongReason = 2,
    }

    private readonly record struct ScoredCandidate(
        RecommendationLibraryEntry Library,
        MovieFeatures Features,
        SimilarityResult Result,
        MatchTier Tier);

    private sealed class EntryScoring(
        MovieFeatures selectedFeatures,
        IReadOnlySet<string> strongReasonCriteria,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights,
        RecommendationOptions options,
        CrowdScoring crowdScoring)
    {
        public ScoredCandidate? TryScore(RecommendationLibraryEntry entry, MovieId selectedMovieId)
        {
            if (entry.Id == selectedMovieId || entry.Review.IsDisliked)
            {
                return null;
            }

            var similarity = SimilarityScorer.Score(
                selectedFeatures,
                entry.Features,
                options,
                genreWeights,
                keywordWeights,
                crowdScoring,
                selectedMovieId,
                entry.Id);

            var tier = Classify(
                similarity,
                SimilarityScorer.StrongMatchThreshold(options, crowdScoring.Active),
                strongReasonCriteria);
            if (tier == MatchTier.None)
            {
                return null;
            }

            return FinishScore(entry, similarity, tier);
        }

        private ScoredCandidate FinishScore(
            RecommendationLibraryEntry entry,
            SimilarityResult similarity,
            MatchTier tier)
        {
            var score = BlendScorer.Score(
                similarity.Score,
                entry.IsWatched ? 1.0 : 0.0,
                options);

            return new ScoredCandidate(
                entry,
                entry.Features,
                new SimilarityResult(score, similarity.Reasons) { Breakdown = similarity.Breakdown },
                tier);
        }
    }
}
