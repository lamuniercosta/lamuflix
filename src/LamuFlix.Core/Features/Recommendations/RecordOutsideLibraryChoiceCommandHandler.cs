using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class RecordOutsideLibraryChoiceCommandHandler(
    IRecommendationCandidateSource candidates,
    OutsideLibraryVisitSnapshotStore visits)
    : ICommandHandler<RecordOutsideLibraryChoiceCommand, Unit>
{
    public async Task<Unit> HandleAsync(
        RecordOutsideLibraryChoiceCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(visits);
        cancellationToken.ThrowIfCancellationRequested();

        await candidates.RecordOutsideLibraryChoiceAsync(command.TmdbId, command.Choice, cancellationToken);

        visits.Invalidate();
        return Unit.Value;
    }
}
