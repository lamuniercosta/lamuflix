using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Channels;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record SearchSubtitlesResult(
    ImmutableArray<SubtitleSearchCandidate> Candidates,
    SubtitleQuota Quota,
    bool DownloadEnabled,
    string DownloadReason,
    IReadOnlyList<SubtitleProviderOutcome> ProviderOutcomes);

public sealed record SubtitleSearchCandidate(
    string CandidateId,
    string Language,
    string ReleaseName,
    int MatchPercent,
    int DownloadCount,
    string ProviderId,
    bool HashMatch);

public sealed record SubtitleSearchSettlement(
    SubtitleProviderOutcome Outcome,
    IReadOnlyList<SubtitleSearchCandidate> Candidates);

public sealed record SubtitleSearchAvailability(bool Enabled, string Reason);

public sealed record SubtitleSearchPrepared(int ProviderCount, SubtitleSearchAvailability Availability);

public sealed class SubtitleSearchProgress
{
    private readonly Channel<SubtitleSearchSettlement> settlements =
        Channel.CreateUnbounded<SubtitleSearchSettlement>();
    private readonly TaskCompletionSource<SubtitleSearchPrepared> prepared =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<SubtitleSearchPrepared> Prepared => prepared.Task;

    public IAsyncEnumerable<SubtitleSearchSettlement> Settlements => settlements.Reader.ReadAllAsync();

    public void ReportPrepared(int providerCount, bool enabled, string reason) =>
        prepared.TrySetResult(new SubtitleSearchPrepared(
            providerCount,
            new SubtitleSearchAvailability(enabled, reason)));

    public void Report(SubtitleSearchSettlement settlement) => settlements.Writer.TryWrite(settlement);

    public void Complete(Exception? exception = null) => settlements.Writer.TryComplete(exception);
}
