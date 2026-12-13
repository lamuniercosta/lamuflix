using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public static class RecommendationSeeAllTargets
{
    public static Task<RecommendationSeeAllTarget> ForRecentAsync(
        IMovieCatalog catalog,
        CancellationToken cancellationToken) =>
        CountAsync(
            catalog,
            new MovieQuery
            {
                Sort = MovieSort.Added,
                Direction = SortDirection.Descending,
                Page = new Page(1, 1),
            },
            query => new RecommendationSeeAllTarget(
                null,
                null,
                null,
                MovieSort.Added,
                SortDirection.Descending,
                query),
            cancellationToken);

    public static Task<RecommendationSeeAllTarget> ForGenreAsync(
        IMovieCatalog catalog,
        int genreId,
        CancellationToken cancellationToken) =>
        CountAsync(
            catalog,
            new MovieQuery { GenreIds = [genreId], Page = new Page(1, 1) },
            count => new RecommendationSeeAllTarget([genreId], null, null, null, null, count),
            cancellationToken);

    public static Task<RecommendationSeeAllTarget> ForDirectorAsync(
        IMovieCatalog catalog,
        int directorId,
        CancellationToken cancellationToken) =>
        CountAsync(
            catalog,
            new MovieQuery { DirectorId = directorId, Page = new Page(1, 1) },
            count => new RecommendationSeeAllTarget(null, directorId, null, null, null, count),
            cancellationToken);

    public static Task<RecommendationSeeAllTarget> ForActorAsync(
        IMovieCatalog catalog,
        int actorId,
        CancellationToken cancellationToken) =>
        CountAsync(
            catalog,
            new MovieQuery { ActorIds = [actorId], Page = new Page(1, 1) },
            count => new RecommendationSeeAllTarget(null, null, [actorId], null, null, count),
            cancellationToken);

    private static async Task<RecommendationSeeAllTarget> CountAsync(
        IMovieCatalog catalog,
        MovieQuery query,
        Func<int, RecommendationSeeAllTarget> create,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        cancellationToken.ThrowIfCancellationRequested();

        var page = await catalog.BrowseAsync(query, cancellationToken);

        return create(page.TotalCount);
    }
}
