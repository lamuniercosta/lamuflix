using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class CachingGetRecommendationRowsQueryHandler(
    GetRecommendationRowsQueryHandler inner,
    IRecommendationRowsVersionSource versionSource,
    RecommendationRowsCache cache,
    TimeProvider timeProvider,
    GenreWeightsCache genreWeightsCache,
    KeywordWeightsCache keywordWeightsCache)
    : IQueryHandler<GetRecommendationRowsQuery, GetRecommendationRowsResult>
{
    public async Task<GetRecommendationRowsResult> HandleAsync(
        GetRecommendationRowsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(versionSource);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(genreWeightsCache);
        ArgumentNullException.ThrowIfNull(keywordWeightsCache);
        cancellationToken.ThrowIfCancellationRequested();

        var genreGeneration = genreWeightsCache.Generation;
        var keywordGeneration = keywordWeightsCache.Generation;
        var version = await versionSource.GetVersionAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var genreText = genreGeneration.ToString(CultureInfo.InvariantCulture);
        var keywordText = keywordGeneration.ToString(CultureInfo.InvariantCulture);
        var key = $"{version}:{genreText}:{keywordText}";

        if (cache.TryGet(key, timeProvider.GetUtcNow(), out var cached))
        {
            return cached;
        }

        var result = await inner.HandleAsync(query, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        cache.Store(key, timeProvider.GetUtcNow(), result);
        return result;
    }
}
