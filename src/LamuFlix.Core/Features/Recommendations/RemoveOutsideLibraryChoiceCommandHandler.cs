using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class RemoveOutsideLibraryChoiceCommandHandler(IRecommendationCandidateSource candidates)
    : ICommandHandler<RemoveOutsideLibraryChoiceCommand, Unit>
{
    public async Task<Unit> HandleAsync(
        RemoveOutsideLibraryChoiceCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        await candidates.RemoveOutsideLibraryChoiceAsync(command.TmdbId, cancellationToken);
        return Unit.Value;
    }
}
