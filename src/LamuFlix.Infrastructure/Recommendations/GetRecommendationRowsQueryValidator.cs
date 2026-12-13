using FluentValidation;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Recommendations;

public sealed class GetRecommendationRowsQueryValidator : AbstractValidator<GetRecommendationRowsQuery>
{
    // ReSharper disable once EmptyConstructor - rule-free validator: the explicit constructor documents the intentionally empty rule set
    public GetRecommendationRowsQueryValidator()
    {
    }
}
