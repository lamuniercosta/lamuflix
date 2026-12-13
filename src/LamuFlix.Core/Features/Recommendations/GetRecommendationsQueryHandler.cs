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

public sealed class GetRecommendationsQueryHandler(
    IMovieRepository movies,
    IRecommendationCandidateSource candidates,
    IRecommendationProfileSource profileSource,
    GenreWeightsCalculator genreWeightsCalculator,
    KeywordWeightsCalculator keywordWeightsCalculator,
    IOptions<RecommendationOptions> options,
    IOptions<TmdbOptions> tmdbOptions)
    : IQueryHandler<GetRecommendationsQuery, ImmutableList<RecommendedMovie>>
{
    private readonly PerSeedRecommendationScorer scorer = new(
        genreWeightsCalculator,
        keywordWeightsCalculator,
        profileSource,
        options,
        tmdbOptions);

    public async Task<ImmutableList<RecommendedMovie>> HandleAsync(
        GetRecommendationsQuery query,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var selected = await movies.GetAsync(query.MovieId, cancellationToken)
            ?? throw new NotFoundException();
        cancellationToken.ThrowIfCancellationRequested();

        var library = await candidates.GetLibraryFeaturesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var entries = library.Entries;
        var partitioned = Partition(entries, query.MovieId, cancellationToken);
        if (IsEmptySelection(partitioned))
        {
            return ImmutableList<RecommendedMovie>.Empty;
        }

        var context = await scorer.LoadContextAsync(
            partitioned.SelectedInLoad,
            query.MovieId,
            library.CrowdLinks,
            cancellationToken);

        var selectedVector = ResolveSelectedVector(partitioned, context.ProfileInputs, query.MovieId);
        if (selectedVector is null)
        {
            return ImmutableList<RecommendedMovie>.Empty;
        }

        var selectedFeatures = MovieFeaturesMapper.From(
            selected,
            includeSignals: true,
            plotEmbedding: selectedVector);

        return scorer.ScoreSeed(
            selectedFeatures,
            entries,
            query.MovieId,
            query.Take,
            context,
            cancellationToken);
    }

    private static PartitionedLibrary Partition(
        IReadOnlyList<RecommendationLibraryEntry> library,
        MovieId selectedMovieId,
        CancellationToken cancellationToken)
    {
        var eligible = new List<RecommendationLibraryEntry>(library.Count);
        var selectedInLoad = false;
        float[]? selectedVector = null;

        foreach (var entry in library)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (entry.Id == selectedMovieId)
            {
                selectedInLoad = true;
                selectedVector = [.. entry.Features.PlotEmbedding];
                continue;
            }

            if (!entry.Review.IsDisliked)
            {
                eligible.Add(entry);
            }
        }

        return new PartitionedLibrary(eligible, selectedInLoad, selectedVector);
    }

    private static bool IsEmptySelection(PartitionedLibrary partitioned)
    {
        if (partitioned.Eligible.Count == 0)
        {
            return true;
        }

        return partitioned.SelectedVector is { } selectedVector && !IsUsable(selectedVector);
    }

    private static float[]? ResolveSelectedVector(
        PartitionedLibrary partitioned,
        RecommendationProfileInputs profileInputs,
        MovieId selectedMovieId)
    {
        if (partitioned.SelectedVector is not null)
        {
            return partitioned.SelectedVector;
        }

        var fallback = new List<float>(profileInputs.CandidateEmbeddings.GetValueOrDefault(
            selectedMovieId,
            ImmutableArray<float>.Empty));
        return IsUsable([.. fallback]) ? [.. fallback] : null;
    }

    private static bool IsUsable(float[]? vector)
    {
        if (vector is null || vector.Length != EmbeddingDimensions.Value)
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

    private readonly record struct PartitionedLibrary(
        List<RecommendationLibraryEntry> Eligible,
        bool SelectedInLoad,
        float[]? SelectedVector);
}
