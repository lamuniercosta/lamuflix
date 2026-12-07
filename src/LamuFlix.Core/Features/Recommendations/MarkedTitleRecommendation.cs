namespace LamuFlix.Core.Features.Recommendations;

public sealed record MarkedTitleRecommendation(
    int RecommendedTmdbId,
    string Title,
    int? ReleaseYear,
    string? PosterPath);
