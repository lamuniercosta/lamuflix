using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;

namespace LamuFlix.Infrastructure.Adapters;

public sealed class TmdbMarkedTitleRecommendationFetcher(TmdbMetadataProvider provider)
    : IMarkedTitleRecommendationFetcher
{
    public Task<MarkedTitleRecommendationFetchResult> FetchAsync(
        int tmdbId,
        CancellationToken cancellationToken) =>
        provider.FetchMarkedTitleRecommendationsAsync(tmdbId, cancellationToken);
}
