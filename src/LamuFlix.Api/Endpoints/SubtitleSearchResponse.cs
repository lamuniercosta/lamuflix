using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Ports;

namespace LamuFlix.Api.Endpoints;

// ReSharper disable NotAccessedPositionalProperty.Global // Serialized by System.Text.Json as the wire shape, never read in code
internal sealed record SubtitleSearchCandidateDto(
    string CandidateId,
    string Language,
    string ReleaseName,
    int MatchPercent,
    int DownloadCount,
    string ProviderId);

internal sealed record SubtitleQuotaDto(int? RemainingDownloads, System.DateTimeOffset? ResetAtUtc);

internal sealed record SubtitleDownloadAvailabilityDto(bool Enabled, string Reason);

internal sealed record SubtitleProviderOutcomeDto(
    string ProviderId,
    string State,
    string Reason,
    SubtitleQuotaDto? Quota);

internal sealed record SubtitleSearchResponse(
    SubtitleSearchCandidateDto[] Candidates,
    SubtitleQuotaDto Quota,
    SubtitleDownloadAvailabilityDto DownloadAvailability,
    SubtitleProviderOutcomeDto[] Providers);
// ReSharper restore NotAccessedPositionalProperty.Global

internal static class SubtitleProviderOutcomeWire
{
    internal static SubtitleProviderOutcomeDto[] Map(IEnumerable<SubtitleProviderOutcome> outcomes) =>
        [.. outcomes.Select(outcome => new SubtitleProviderOutcomeDto(
            outcome.ProviderId,
            SubtitleProviderOutcomeNames.State(outcome.State),
            SubtitleProviderOutcomeNames.Reason(outcome.Reason),
            outcome.Quota is null
                ? null
                : new SubtitleQuotaDto(outcome.Quota.RemainingDownloads, outcome.Quota.ResetAtUtc)))];

    internal static object[] Extension(IEnumerable<SubtitleProviderOutcome> outcomes) =>
        [.. Map(outcomes).Select(outcome => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["providerId"] = outcome.ProviderId,
            ["state"] = outcome.State,
            ["reason"] = outcome.Reason,
            ["quota"] = outcome.Quota is null
                ? null
                : new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["remainingDownloads"] = outcome.Quota.RemainingDownloads,
                    ["resetAtUtc"] = outcome.Quota.ResetAtUtc,
                },
        })];
}
