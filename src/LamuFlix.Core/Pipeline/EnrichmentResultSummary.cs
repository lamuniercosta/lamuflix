using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Pipeline;

public sealed record EnrichmentResultSummary(
    DateTimeOffset? LatestEnrichedAt,
    int FailedCount,
    EnrichmentFailureCategory? MostFrequentCategory)
{
    public static EnrichmentResultSummary Empty => new(null, 0, null);
}
