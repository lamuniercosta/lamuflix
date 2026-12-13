using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace LamuFlix.Api.Endpoints;

// ReSharper disable NotAccessedPositionalProperty.Global // Serialized by System.Text.Json as the frozen wire shapes, never read in code
internal sealed record RecommendationRowsDto(
    bool HasSeeds,
    IReadOnlyList<RecommendationRowDto> Rows);

/// <summary>
/// One composed feed row. <see cref="Kind"/> is one of: series, becauseYouLiked, recent, short,
/// genreToWatch, highlyRated, romcomsLoved, genreLoved, director, actor, highestRated, decadeLoved.
/// </summary>
internal sealed record RecommendationRowDto(
    string Key,
    string Kind,
    bool Rewatch,
    RecommendationRowSubjectDto? Subject,
    RecommendationRowSeeAllDto? SeeAll,
    IReadOnlyList<RecommendationRowItemDto> Items);

internal sealed record RecommendationRowSubjectDto(int Id, string Name);

internal sealed record RecommendationRowSeeAllDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<int>? GenreIds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DirectorId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<int>? ActorIds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sort,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direction,
    int Count);

internal sealed record RecommendationRowItemDto(
    MovieSummaryResponse Movie,
    string? Evidence);
// ReSharper restore NotAccessedPositionalProperty.Global
