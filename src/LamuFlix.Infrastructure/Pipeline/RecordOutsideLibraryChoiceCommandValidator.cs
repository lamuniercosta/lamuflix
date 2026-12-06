using FluentValidation;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Pipeline;

public sealed class RecordOutsideLibraryChoiceCommandValidator : AbstractValidator<RecordOutsideLibraryChoiceCommand>
{
    public RecordOutsideLibraryChoiceCommandValidator()
    {
        RuleFor(command => command.TmdbId).GreaterThan(0);
        RuleFor(command => command.Choice).NotNull();
    }
}
