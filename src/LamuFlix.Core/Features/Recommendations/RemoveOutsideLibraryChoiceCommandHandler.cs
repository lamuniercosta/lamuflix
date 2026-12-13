using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class RemoveOutsideLibraryChoiceCommandHandler(
    IRecommendationCandidateSource candidates,
    OutsideLibraryVisitSnapshotStore visits)
    : ICommandHandler<RemoveOutsideLibraryChoiceCommand, Unit>
{
    public async Task<Unit> HandleAsync(
        RemoveOutsideLibraryChoiceCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(visits);
        cancellationToken.ThrowIfCancellationRequested();

        await candidates.RemoveOutsideLibraryChoiceAsync(command.TmdbId, cancellationToken);

        // Only a committed choice removal invalidates the pinned visit; a failed write
        // leaves the active snapshot valid.
        visits.Invalidate();
        return Unit.Value;
    }
}
