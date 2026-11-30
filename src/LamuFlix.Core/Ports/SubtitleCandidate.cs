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
}

public sealed record SubtitleQuota(int? RemainingDownloads, System.DateTimeOffset? ResetAtUtc)
{
    public static readonly SubtitleQuota Unknown = new(RemainingDownloads: null, ResetAtUtc: null);

    public bool IsExhausted => RemainingDownloads is <= 0;
}

public sealed record SubtitleSearchResult(
    System.Collections.Generic.IReadOnlyList<SubtitleCandidate> Candidates,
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
