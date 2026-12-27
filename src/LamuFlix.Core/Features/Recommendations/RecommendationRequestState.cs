using System;
using System.Collections.Generic;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

internal sealed class RecommendationRequestState
{
    private readonly Dictionary<MovieId, PreparedMovie> prepared = [];
    private int pairScoreCount;

    public RecommendationRequestState(
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        CrowdScoring crowdScoring)
    {
        ArgumentNullException.ThrowIfNull(options);
        var keywordWeights = SimilarityScorer.PrepareKeywordWeights(options, keywordCounts);
        Options = options;
        var names = new NameInterner();
        CrowdContext = new ScoringContext(options, genreWeights, keywordWeights, crowdScoring, names);
        NoCrowdContext = new ScoringContext(options, genreWeights, keywordWeights, CrowdScoring.Disabled, names);
    }

    public RecommendationOptions Options { get; }

    public ScoringContext CrowdContext { get; }

    public ScoringContext NoCrowdContext { get; }

    public int PairScoreCount => pairScoreCount;

    public FastSimilarity ScoreValues(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        pairScoreCount++;
        return SimilarityScorer.ScorePreparedValues(a, b, context);
    }

    public PreparedMovie PrepareSeed(MovieId id, MovieFeatures features)
    {
        if (prepared.TryGetValue(id, out var entry) && ReferenceEquals(entry.Features, features))
        {
            return entry;
        }

        return new PreparedMovie(features, CrowdContext, id);
    }

    public PreparedMovie PrepareSeed(MovieFeatures features) =>
        new(features, CrowdContext);

    public PreparedMovie GetOrPrepareLibrary(MovieId id, MovieFeatures features)
    {
        if (prepared.TryGetValue(id, out var entry) && ReferenceEquals(entry.Features, features))
        {
            return entry;
        }

        var created = new PreparedMovie(features, CrowdContext, id);
        prepared[id] = created;
        return created;
    }
}
