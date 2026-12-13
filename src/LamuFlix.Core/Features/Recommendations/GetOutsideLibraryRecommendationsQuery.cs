using System.Collections.Generic;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record GetOutsideLibraryRecommendationsQuery
{
    public GetOutsideLibraryRecommendationsQuery(
        int page = 1,
        int pageSize = 20,
        OutsideLibrarySort? sort = null,
        string? seed = null,
        int? decade = null)
    {
        Page = page;
        PageSize = pageSize;
        Sort = sort ?? OutsideLibrarySort.Match;
        Seed = seed;
        Decade = decade;
    }

    public int Page { get; init; }

    public int PageSize { get; init; }

    public OutsideLibrarySort Sort { get; init; }

    public string? Seed { get; init; }

    public int? Decade { get; init; }
}

public sealed record GetOutsideLibraryRecommendationsResult(
    OutsideLibraryPageResult Page);
