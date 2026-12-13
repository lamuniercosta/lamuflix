using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryHandler(
    IRecommendationCandidateSource candidates,
    OutsideLibraryVisitSnapshotStore visits,
    IOptions<RecommendationOptions> options,
    ILogger<GetOutsideLibraryRecommendationsQueryHandler> logger)
    : IQueryHandler<GetOutsideLibraryRecommendationsQuery, GetOutsideLibraryRecommendationsResult>
{
    public async Task<GetOutsideLibraryRecommendationsResult> HandleAsync(
        GetOutsideLibraryRecommendationsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(visits);
        cancellationToken.ThrowIfCancellationRequested();

        var visit = query.Page == 1
            ? await visits.BuildAndPublishAsync(BuildPinnedListAsync, cancellationToken)
            : await visits.GetOrBuildAsync(BuildPinnedListAsync, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var page = OutsideLibraryPagePipeline.Apply(
            visit.Items,
            query.Page,
            query.PageSize,
            query.Sort ?? OutsideLibrarySort.Match,
            query.Seed,
            query.Decade);
        return new GetOutsideLibraryRecommendationsResult(page);
    }

    private async Task<IReadOnlyList<OutsideLibraryRecommendation>> BuildPinnedListAsync(
        long generation,
        CancellationToken cancellationToken)
    {
        _ = generation;
        var snapshot = await candidates.GetOutsideLibraryRecommendationsAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var pinned = snapshot.AdmittedCards
            ?? OutsideLibraryCollectionSelection.SelectRankedWholeList(snapshot, options.Value);
        if (pinned.Count == 0)
        {
            LogEmpty(snapshot, pinned);
        }

        return pinned;
    }

    private void LogEmpty(OutsideLibraryRecommendationSnapshot snapshot, IReadOnlyList<OutsideLibraryRecommendation> served)
    {
        var diagnostics = snapshot.AdmissionDiagnostics;
        var ranked = diagnostics is not null
            ? diagnostics.ImdbFloorRejected + diagnostics.EvidenceDeferred
            : CountRanked(snapshot, served);
        var reason = diagnostics switch
        {
            _ when snapshot.Contributions.Count == 0 => "no-contributions",
            _ when ranked == 0 => "no-ranked-candidates",
            { EvidenceDeferred: > 0 } => "unresolved-evidence",
            { ImdbFloorRejected: > 0 } => "imdb-floor-rejected",
            _ => "no-admitted-candidates",
        };

        logger.LogInformation(
            "Outside-library recommendations empty reason={Reason} contributions={Contributions} ranked={Ranked} imdbFloorRejected={ImdbFloorRejected} evidenceDeferred={EvidenceDeferred} evidenceLimit={EvidenceLimit}",
            reason,
            snapshot.Contributions.Count,
            ranked,
            diagnostics?.ImdbFloorRejected,
            diagnostics?.EvidenceDeferred,
            diagnostics?.EvidenceLimit);
    }

    private int CountRanked(
        OutsideLibraryRecommendationSnapshot snapshot,
        IReadOnlyList<OutsideLibraryRecommendation> served) =>
        snapshot.AdmittedCards is null ? served.Count : OutsideLibraryRanking.RankAll(snapshot, options.Value).Count;
}
