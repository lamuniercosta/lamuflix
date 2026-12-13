using System.Collections.Generic;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Features.Recommendations;

// ReSharper disable NotAccessedPositionalProperty.Global // Public port contract consumed by callers and tests
public sealed record RecommendationEntityIdentity(int Id, string Name);

public sealed record RecommendationLibraryEntryIdentities(
    MovieId MovieId,
    IReadOnlyList<RecommendationEntityIdentity> Genres,
    IReadOnlyList<RecommendationEntityIdentity> Directors,
    IReadOnlyList<RecommendationEntityIdentity> Actors);
// ReSharper restore NotAccessedPositionalProperty.Global
