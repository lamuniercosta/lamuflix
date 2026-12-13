using System.Globalization;
using FluentValidation;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.Infrastructure.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryValidator
    : AbstractValidator<GetOutsideLibraryRecommendationsQuery>
{
    public GetOutsideLibraryRecommendationsQueryValidator()
    {
        RuleFor(query => query.Page).GreaterThan(0);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
        RuleFor(query => query.Sort).NotNull();
        RuleFor(query => query.Seed)
            .Must(IsCanonicalSeed)
            .When(query => query.Seed is not null);
        RuleFor(query => query.Decade)
            .Must(IsCanonicalDecade)
            .When(query => query.Decade is not null);
    }

    private static bool IsCanonicalDecade(int? decade) =>
        decade is >= 1000 and <= 9990 && decade.Value % 10 == 0;

    private static bool IsCanonicalSeed(string? seed)
    {
        if (seed is null)
        {
            return false;
        }

        var separator = seed.IndexOf(':');
        if (separator <= 0)
        {
            return false;
        }

        var prefix = seed[..separator];
        if (prefix is not ("movie" or "tmdb"))
        {
            return false;
        }

        return IsCanonicalPositiveId(seed[(separator + 1)..]);
    }

    private static bool IsCanonicalPositiveId(string value)
    {
        if (value.Length == 0 || value[0] == '0')
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
    }
}
