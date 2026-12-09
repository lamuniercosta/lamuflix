using System.Collections.Generic;

namespace LamuFlix.Core.Ports;

public enum SubtitleProviderState
{
    Off = 0,
    Unusable = 1,
    Ok = 2,
    Quota = 3,
    Timeout = 4,
    Failed = 5,
}

public enum SubtitleProviderReason
{
    Off = 0,
    UnsafeBaseUrl = 1,
    ProviderNotConfigured = 2,
    Ok = 3,
    Empty = 4,
    SearchRateLimited = 5,
    ProviderTimeout = 6,
    ProviderUnavailable = 7,
    NoSearchInput = 8,
    LanguageNotOffered = 9,
}

public sealed record SubtitleProviderOutcome(
    string ProviderId,
    SubtitleProviderState State,
    SubtitleProviderReason Reason,
    SubtitleQuota? Quota = null);

public sealed record SubtitleCandidate(
    long FileId,
    string Language,
    int DownloadCount,
    bool MatchesMovieHash,
    string? ReleaseName = null)
{
    public string ProviderId { get; init; } = string.Empty;

    public string FileReference { get; init; } = string.Empty;

    public bool? ExplicitHashMatch { get; init; }
}

public static class SubtitleProviderOutcomeNames
{
    public static string State(SubtitleProviderState state) => state switch
    {
        SubtitleProviderState.Off => "off",
        SubtitleProviderState.Unusable => "unusable",
        SubtitleProviderState.Ok => "ok",
        SubtitleProviderState.Quota => "quota",
        SubtitleProviderState.Timeout => "timeout",
        _ => "failed",
    };

    public static string Reason(SubtitleProviderReason reason) => reason switch
    {
        SubtitleProviderReason.Off => "off",
        SubtitleProviderReason.UnsafeBaseUrl => "unsafe_base_url",
        SubtitleProviderReason.ProviderNotConfigured => "provider_not_configured",
        SubtitleProviderReason.Ok => "ok",
        SubtitleProviderReason.Empty => "empty",
        SubtitleProviderReason.SearchRateLimited => "search_rate_limited",
        SubtitleProviderReason.ProviderTimeout => "provider_timeout",
        SubtitleProviderReason.NoSearchInput => "no_search_input",
        SubtitleProviderReason.LanguageNotOffered => "language_not_offered",
        _ => "provider_unavailable",
    };
}

public sealed record SubtitleQuota(int? RemainingDownloads, System.DateTimeOffset? ResetAtUtc)
{
    public static readonly SubtitleQuota Unknown = new(RemainingDownloads: null, ResetAtUtc: null);

    public bool IsExhausted => RemainingDownloads is <= 0;
}

public sealed record SubtitleSearchResult(
    IReadOnlyList<SubtitleCandidate> Candidates,
    SubtitleQuota Quota)
{
    public string ProviderId { get; init; } = string.Empty;

    public IReadOnlyList<SubtitleProviderOutcome> ProviderOutcomes { get; init; } = [];

    public SubtitleProviderOutcome Outcome =>
        new(ProviderId, SubtitleProviderState.Ok,
            Candidates.Count == 0 ? SubtitleProviderReason.Empty : SubtitleProviderReason.Ok,
            Quota);
}

public sealed record SubtitleDownload(byte[] Content, SubtitleQuota Quota)
{
    public string ProviderId { get; init; } = string.Empty;
}
