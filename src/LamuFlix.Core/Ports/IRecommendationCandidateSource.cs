using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Core.Ports;

public interface IRecommendationCandidateSource
{
    Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        MovieId selectedMovieId,
        int? collectionId,
        CancellationToken ct);

    Task<RecommendationLibrarySnapshot> GetLibraryFeaturesAsync(CancellationToken ct);

    Task<IReadOnlyList<RecommendationLibraryEntryIdentities>> GetLibraryEntityIdentitiesAsync(CancellationToken ct);

    Task<OutsideLibraryRecommendationSnapshot> GetOutsideLibraryRecommendationsAsync(
        CancellationToken ct,
        int batch = 1);

    Task RecordOutsideLibraryChoiceAsync(int tmdbId, OutsideLibraryChoice choice, CancellationToken ct);

    Task RemoveOutsideLibraryChoiceAsync(int tmdbId, CancellationToken ct);
}
