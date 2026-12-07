using FluentValidation;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryValidator
    : AbstractValidator<GetOutsideLibraryRecommendationsQuery>
{
    public GetOutsideLibraryRecommendationsQueryValidator()
    {
        RuleFor(query => query.Batch).GreaterThan(0);
    }
}
