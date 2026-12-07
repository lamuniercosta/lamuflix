namespace LamuFlix.Infrastructure.Persistence.Records;

public sealed class MarkedTitleRecommendationRecord
{
    public required int MarkedTmdbId { get; set; }

    public required int RecommendedTmdbId { get; set; }

    public required string Title { get; set; }

    public int? ReleaseYear { get; set; }

    public string? PosterPath { get; set; }
}
