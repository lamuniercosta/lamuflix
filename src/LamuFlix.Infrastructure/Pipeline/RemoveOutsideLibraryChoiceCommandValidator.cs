using FluentValidation;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Pipeline;

public sealed class RemoveOutsideLibraryChoiceCommandValidator : AbstractValidator<RemoveOutsideLibraryChoiceCommand>
{
    public RemoveOutsideLibraryChoiceCommandValidator()
    {
        RuleFor(command => command.TmdbId).GreaterThan(0);
    }
}
