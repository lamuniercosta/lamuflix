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
    IOptions<RecommendationOptions> options,
    ILogger<GetOutsideLibraryRecommendationsQueryHandler> logger)
    : IQueryHandler<GetOutsideLibraryRecommendationsQuery, IReadOnlyList<OutsideLibraryRecommendation>>
{
    public async Task<IReadOnlyList<OutsideLibraryRecommendation>> HandleAsync(
        GetOutsideLibraryRecommendationsQuery query,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var snapshot = await candidates.GetOutsideLibraryRecommendationsAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var cards = snapshot.AdmittedCards ?? OutsideLibraryRanking.Rank(snapshot, options.Value);
        if (cards.Count == 0)
        {
            LogEmpty(snapshot, cards);
        }

        return cards;
    }

    private void LogEmpty(OutsideLibraryRecommendationSnapshot snapshot, IReadOnlyList<OutsideLibraryRecommendation> served)
    {
        var ranked = snapshot.AdmittedCards is null
            ? served.Count
            : OutsideLibraryRanking.Rank(snapshot, options.Value).Count;
        string reason;
        if (snapshot.Contributions.Count == 0)
        {
            reason = "no-contributions";
        }
        else if (ranked == 0)
        {
            reason = "no-ranked-candidates";
        }
        else if (snapshot.AdmittedCards is not null)
        {
            reason = "no-admitted-candidates";
        }
        else
        {
            reason = "all-candidates-filtered";
        }

        logger.LogInformation(
            "Outside-library recommendations empty reason={Reason} contributions={Contributions} ranked={Ranked}",
            reason,
            snapshot.Contributions.Count,
            ranked);
    }
}
