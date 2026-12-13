using System.Collections.Generic;

namespace LamuFlix.Core.Features.Recommendations;

// ReSharper disable NotAccessedPositionalProperty.Global // Public query and result contracts consumed by the endpoint and tests
public sealed record GetRecommendationRowsQuery;

public sealed record GetRecommendationRowsResult(
    bool HasSeeds,
    IReadOnlyList<RecommendationComposedRow> Rows);
// ReSharper restore NotAccessedPositionalProperty.Global
