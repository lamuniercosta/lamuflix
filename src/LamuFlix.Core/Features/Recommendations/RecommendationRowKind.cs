using System.Collections.Generic;
using Ardalis.SmartEnum;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

// ReSharper disable NotAccessedPositionalProperty.Global // Public candidate-row contract consumed by the composer, handler and tests
public sealed class RecommendationRowKind : SmartEnum<RecommendationRowKind, string>
{
    private const string SeriesValue = "series";
    private const string BecauseYouLikedValue = "becauseYouLiked";
    private const string RecentValue = "recent";
    private const string ShortValue = "short";
    private const string GenreToWatchValue = "genreToWatch";
    private const string HighlyRatedValue = "highlyRated";
    private const string RomcomsLovedValue = "romcomsLoved";
    private const string GenreLovedValue = "genreLoved";
    private const string DirectorValue = "director";
    private const string ActorValue = "actor";
    private const string HighestRatedValue = "highestRated";
    private const string DecadeLovedValue = "decadeLoved";

    public static readonly RecommendationRowKind Series = new(SeriesValue);

    public static readonly RecommendationRowKind BecauseYouLiked = new(BecauseYouLikedValue);

    public static readonly RecommendationRowKind Recent = new(RecentValue);

    public static readonly RecommendationRowKind Short = new(ShortValue);

    public static readonly RecommendationRowKind GenreToWatch = new(GenreToWatchValue);

    public static readonly RecommendationRowKind HighlyRated = new(HighlyRatedValue);

    public static readonly RecommendationRowKind RomcomsLoved = new(RomcomsLovedValue);

    public static readonly RecommendationRowKind GenreLoved = new(GenreLovedValue);

    public static readonly RecommendationRowKind Director = new(DirectorValue);

    public static readonly RecommendationRowKind Actor = new(ActorValue);

    public static readonly RecommendationRowKind HighestRated = new(HighestRatedValue);

    public static readonly RecommendationRowKind DecadeLoved = new(DecadeLovedValue);

    private RecommendationRowKind(string name)
        : base(name, name)
    {
    }
}

public sealed record RecommendationRowSubject(int Id, string Name);

public sealed record RecommendationSeeAllTarget(
    IReadOnlyList<int>? GenreIds,
    int? DirectorId,
    IReadOnlyList<int>? ActorIds,
    MovieSort? Sort,
    SortDirection? Direction,
    int Count);

public sealed record RecommendationRowItem(MovieSummary Movie, string? Evidence, double? Score);

public sealed record RecommendationCandidateRow(
    RecommendationRowKind Kind,
    RecommendationRowSubject? Subject,
    RecommendationSeeAllTarget? SeeAll,
    IReadOnlyList<RecommendationRowItem> Items)
{
    public string Key => Subject is null ? Kind.Name : $"{Kind.Name}:{Subject.Id}";

    public RecommendationCandidateRow WithSeeAll(RecommendationSeeAllTarget? seeAll) =>
        this with { SeeAll = seeAll };
}
// ReSharper restore NotAccessedPositionalProperty.Global
