using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class GetRecommendationRowsQueryHandler(
    IRecommendationCandidateSource candidates,
    IMovieCatalog catalog,
    IRecommendationProfileSource profileSource,
    GenreWeightsCalculator genreWeightsCalculator,
    KeywordWeightsCalculator keywordWeightsCalculator,
    IOptions<RecommendationOptions> options,
    IOptions<TmdbOptions> tmdbOptions)
    : IQueryHandler<GetRecommendationRowsQuery, GetRecommendationRowsResult>
{
    private readonly PerSeedRecommendationScorer scorer = new(
        genreWeightsCalculator,
        keywordWeightsCalculator,
        profileSource,
        options,
        tmdbOptions);

    public async Task<GetRecommendationRowsResult> HandleAsync(
        GetRecommendationRowsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var library = await candidates.GetLibraryFeaturesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var identities = await candidates.GetLibraryEntityIdentitiesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var entries = library.Entries;
        var seeds = EligibleSeeds(entries, cancellationToken);
        var becauseYouLiked = await BuildBecauseYouLikedAsync(library, entries, seeds, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var recent = await RecommendationRowCatalogPools.RecentAsync(catalog, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var rows = RecommendationRowComposer.Compose(
            new RecommendationRowFeedInput
            {
                Series = RecommendationRowCatalogPools.Series(entries),
                BecauseYouLiked = becauseYouLiked,
                Recent = recent,
                Short = RecommendationRowCatalogPools.Short(entries),
                GenreToWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities),
                HighlyRated = RecommendationRowCatalogPools.HighlyRated(entries),
                RomcomsLoved = RecommendationRowCatalogPools.RomcomsLoved(entries),
                GenreLoved = RecommendationRowEntityPools.GenreLoved(entries, identities),
                Entries = entries,
                Identities = identities,
                Director = RecommendationRowEntityPools.Director(entries, identities),
                Actor = RecommendationRowEntityPools.Actor(entries, identities),
                HighestRated = RecommendationRowCatalogPools.HighestRated(entries),
                DecadeLoved = RecommendationRowEntityPools.DecadeLoved(entries),
            },
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var withSeeAll = await AttachSeeAllAsync(rows, cancellationToken);

        return new GetRecommendationRowsResult(seeds.Count > 0, withSeeAll);
    }

    private async Task<IReadOnlyList<RecommendationCandidateRow>> BuildBecauseYouLikedAsync(
        RecommendationLibrarySnapshot library,
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntry> seeds,
        CancellationToken cancellationToken)
    {
        if (seeds.Count == 0)
        {
            return [];
        }

        var context = await scorer.LoadContextAsync(
            selectedInLoad: true,
            seeds[0].Id,
            library.CrowdLinks,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var rows = new List<RecommendationCandidateRow>(seeds.Count);
        foreach (var seed in seeds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pool = RecommendationRowSimilarityPools.BuildForSeed(
                seed,
                entries,
                scorer,
                context,
                cancellationToken);
            if (pool.Candidate is { } candidate)
            {
                rows.Add(candidate);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        return rows;
    }

    private async Task<IReadOnlyList<RecommendationComposedRow>> AttachSeeAllAsync(
        IReadOnlyList<RecommendationComposedRow> rows,
        CancellationToken cancellationToken)
    {
        var result = new List<RecommendationComposedRow>(rows.Count);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(await WithSeeAllAsync(row, cancellationToken));
        }

        cancellationToken.ThrowIfCancellationRequested();

        return result;
    }

    private async Task<RecommendationComposedRow> WithSeeAllAsync(
        RecommendationComposedRow row,
        CancellationToken cancellationToken)
    {
        if (row.Subject is not { } subject)
        {
            return row;
        }

        if (row.Kind.Equals(RecommendationRowKind.GenreToWatch))
        {
            return row with { SeeAll = await RecommendationSeeAllTargets.ForGenreAsync(catalog, subject.Id, cancellationToken) };
        }

        if (row.Kind.Equals(RecommendationRowKind.Director))
        {
            return row with { SeeAll = await RecommendationSeeAllTargets.ForDirectorAsync(catalog, subject.Id, cancellationToken) };
        }

        return row.Kind.Equals(RecommendationRowKind.Actor)
            ? row with { SeeAll = await RecommendationSeeAllTargets.ForActorAsync(catalog, subject.Id, cancellationToken) }
            : row;
    }

    private static List<RecommendationLibraryEntry> EligibleSeeds(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        CancellationToken cancellationToken)
    {
        var seeds = new List<RecommendationLibraryEntry>();
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsEligibleSeed(entry))
            {
                seeds.Add(entry);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        return seeds;
    }

    private static bool IsEligibleSeed(RecommendationLibraryEntry entry) =>
        entry.Review.IsLiked
        && entry.Summary.EnrichmentStatus != EnrichmentStatus.Pending
        && IsUsable(entry.Features.PlotEmbedding);

    private static bool IsUsable(ImmutableArray<float> vector)
    {
        if (vector.IsDefaultOrEmpty || vector.Length != EmbeddingDimensions.Value)
        {
            return false;
        }

        var normSquared = 0.0;
        foreach (var value in vector)
        {
            if (!float.IsFinite(value))
            {
                return false;
            }

            normSquared += value * value;
        }

        return normSquared > 0.0;
    }
}
