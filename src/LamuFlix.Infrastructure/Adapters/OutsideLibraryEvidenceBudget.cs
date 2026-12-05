using System;
using System.Net.Http;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Adapters;

public sealed class OutsideLibraryEvidenceBudget(int ceiling, DateOnly usageDate)
{
    public static readonly HttpRequestOptionsKey<OutsideLibraryEvidenceBudget?> DiscoveryBudgetKey =
        new("LamuFlix.OutsideLibrary.DiscoveryBudget");

    public int Ceiling { get; } = Math.Clamp(
        ceiling,
        0,
        OutsideLibraryCollectionSelection.MaxAdmitted);

    public DateOnly UsageDate { get; } = usageDate;

    public int UsedSends { get; private set; }

    public int ExternalIdCalls { get; private set; }

    public bool CacheOnly { get; private set; }

    public bool CanCallExternalIds =>
        !CacheOnly && ExternalIdCalls < Ceiling && UsedSends < Ceiling;

    public bool CanStartSend => !CacheOnly && UsedSends < Ceiling;

    internal string? GetLimitReason(bool quotaEnabled) => this switch
    {
        _ when !quotaEnabled => "omdb-quota-disabled",
        { CacheOnly: true } or { Ceiling: 0 } => "omdb-quota-exhausted",
        { CanStartSend: false } => "omdb-load-ceiling",
        { CanCallExternalIds: false } => "tmdb-load-ceiling",
        _ => null,
    };

    public bool TryStartSend()
    {
        if (CacheOnly || UsedSends >= Ceiling)
        {
            return false;
        }

        UsedSends++;
        return true;
    }

    public void CountExternalId() => ExternalIdCalls++;

    public void Deny() => CacheOnly = true;
}
