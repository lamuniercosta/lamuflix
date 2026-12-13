using System.Collections.Generic;
using LamuFlix.Core.Library;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record GetOutsideLibraryRecommendationsQuery
{
    public GetOutsideLibraryRecommendationsQuery(
        int page = 1,
        int pageSize = 20,
        OutsideLibrarySort? sort = null,
        IReadOnlyList<string>? seeds = null,
        IReadOnlyList<int>? decades = null)
    {
        Page = page;
        PageSize = pageSize;
        Sort = sort ?? OutsideLibrarySort.Match;
        Seeds = seeds ?? [];
        Decades = decades ?? [];
    }

    public int Page { get; init; }

    public int PageSize { get; init; }

    public OutsideLibrarySort Sort { get; init; }

    public IReadOnlyList<string> Seeds { get; init; }

    public IReadOnlyList<int> Decades { get; init; }
}

public sealed record GetOutsideLibraryRecommendationsResult(
    OutsideLibraryPageResult Page);
