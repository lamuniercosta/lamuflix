using System.Collections.Generic;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record GetOutsideLibraryRecommendationsQuery(int Batch = 1);

public sealed record GetOutsideLibraryRecommendationsResult(
    int Batch,
    IReadOnlyList<OutsideLibraryRecommendation> Cards);
