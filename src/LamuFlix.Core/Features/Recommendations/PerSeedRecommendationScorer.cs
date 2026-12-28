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

public sealed class PerSeedScoringContext
{
    private RecommendationRequestState? state;

    public PerSeedScoringContext(
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        RecommendationProfileInputs profileInputs,
        CrowdScoring crowdScoring)
    {
        GenreWeights = genreWeights;
        KeywordCounts = keywordCounts;
        ProfileInputs = profileInputs;
        CrowdScoring = crowdScoring;
    }

    public GenreWeights GenreWeights { get; }

    public KeywordCounts KeywordCounts { get; }

    public RecommendationProfileInputs ProfileInputs { get; }

    public CrowdScoring CrowdScoring { get; }

    internal RecommendationRequestState GetState(RecommendationOptions options)
    {
        var current = state;
        if (current is not null && ReferenceEquals(current.Options, options))
        {
            return current;
        }

        var created = new RecommendationRequestState(options, GenreWeights, KeywordCounts, CrowdScoring);
        state = created;
        return created;
    }

    internal int PairScoreCount => state?.PairScoreCount ?? 0;
}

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

        var profileInputs = selectedInLoad
            ? new RecommendationProfileInputs(
                [],
                ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)
            : await profileSource.GetProfileInputsAsync(
                [selectedMovieId],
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
        var state = context.GetState(recommendationOptions);
        var strongReasonCriteria = new HashSet<string>(
            recommendationOptions.StrongReasonCriteria ?? [],
            System.StringComparer.OrdinalIgnoreCase);
        var seed = state.PrepareSeed(selectedMovieId, selectedFeatures);

        var scored = Score(
            seed,
            entries,
            selectedMovieId,
            strongReasonCriteria,
            recommendationOptions,
            state,
            cancellationToken);

        var relevanceOffset = BlendScorer.NonNegativeOffset(scored.Select(item => item.BlendedScore));
        var aboveBar = scored.Where(item => item.Tier == MatchTier.AboveBar).ToList();
        var strongReason = scored.Where(item => item.Tier == MatchTier.StrongReason).ToList();

        var selectedIds = SelectTier(aboveBar, take, seed, recommendationOptions, context, relevanceOffset);
        var strongReasonBudget = System.Math.Max(0, take - selectedIds.Count);
        var strongReasonIds = SelectTier(strongReason, strongReasonBudget, seed, recommendationOptions, context, relevanceOffset);

        var byId = scored.ToDictionary(item => item.Library.Id);

        return
        [
            .. selectedIds
                .Concat(strongReasonIds)
                .Select(id => byId[id])
                .Select(item => ToRecommended(item, seed, state, recommendationOptions)),
        ];
    }

    private static ImmutableList<MovieId> SelectTier(
        IReadOnlyList<ScoredCandidate> tier,
        int budget,
        PreparedMovie seed,
        RecommendationOptions options,
        PerSeedScoringContext context,
        double relevanceOffset)
    {
        if (budget <= 0 || tier.Count == 0)
        {
            return ImmutableList<MovieId>.Empty;
        }

        var mmrCandidates = tier
            .Select(item => new MmrCandidate(
                item.Library.Id,
                item.BlendedScore + relevanceOffset,
                item.Features))
            .ToList();
        var mmrOrder = MmrSelector.SelectWithState(
            mmrCandidates,
            budget,
            options.MmrLambda,
            options,
            context.GenreWeights,
            context.KeywordCounts,
            int.MaxValue,
            int.MaxValue,
            context);

        return SeedCollectionGrouper.GroupWithState(
            mmrCandidates,
            mmrOrder,
            seed.Features,
            budget,
            options,
            context.GenreWeights,
            context.KeywordCounts,
            context,
            seed);
    }

    private static List<ScoredCandidate> Score(
        PreparedMovie seed,
        IReadOnlyList<RecommendationLibraryEntry> library,
        MovieId selectedMovieId,
        IReadOnlySet<string> strongReasonCriteria,
        RecommendationOptions options,
        RecommendationRequestState state,
        CancellationToken cancellationToken)
    {
        var scored = new List<ScoredCandidate>(library.Count);
        var crowd = state.CrowdContext;
        var minimumSimilarity = SimilarityScorer.StrongMatchThreshold(options, crowd.Crowd.Active);

        foreach (var entry in library)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!IsEligible(entry, selectedMovieId))
            {
                continue;
            }

            var prepared = state.GetOrPrepareLibrary(entry.Id, entry.Features);
            var similarity = state.ScoreValues(seed, prepared, crowd);
            var tier = ClassifyPrepared(similarity, crowd, minimumSimilarity, strongReasonCriteria);
            if (tier == MatchTier.None)
            {
                continue;
            }

            var blended = BlendScorer.Score(similarity.Score, WatchedSignal(entry), options);
            scored.Add(new ScoredCandidate(entry, entry.Features, prepared, blended, tier));
        }

        return scored;
    }

    private static bool IsEligible(RecommendationLibraryEntry entry, MovieId selectedMovieId) =>
        entry.Id != selectedMovieId && !entry.Review.IsDisliked;

    private static double WatchedSignal(RecommendationLibraryEntry entry) => entry.IsWatched ? 1.0 : 0.0;

    private static MatchTier ClassifyPrepared(
        FastSimilarity similarity,
        ScoringContext context,
        double minimumSimilarity,
        IReadOnlySet<string> strongReasonCriteria)
    {
        if (similarity.Score >= minimumSimilarity)
        {
            return MatchTier.AboveBar;
        }

        return SimilarityScorer.IsStrongReasonPrepared(similarity, context, strongReasonCriteria)
            ? MatchTier.StrongReason
            : MatchTier.None;
    }

    private static RecommendedMovie ToRecommended(
        ScoredCandidate item,
        PreparedMovie seed,
        RecommendationRequestState state,
        RecommendationOptions options)
    {
        var full = SimilarityScorer.ScorePreparedFull(seed, item.Prepared, state.CrowdContext);
        var result = new SimilarityResult(item.BlendedScore, full.Reasons) { Breakdown = full.Breakdown };
        return new RecommendedMovie(
            item.Library.Summary,
            item.BlendedScore,
            SimilarityScorer.BuildEvidence(result, options));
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
        PreparedMovie Prepared,
        double BlendedScore,
        MatchTier Tier);
}
