using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class MovieClearMetadataTests
{
    private const string PosterUrl = "https://example.test/poster.jpg";
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ClearMetadata_NullsMetadataAndPreservesEveryUnrelatedField()
    {
        var id = new MovieId(11);
        var title = Faker.Lorem.GetFirstWord();
        var path = new LibraryPath("C:/library/clear.mkv");
        var format = new MediaFormat("mkv");
        var enrichedAt = Now.AddHours(-2);
        var lastAttemptAt = Now.AddHours(-1);
        var movie = Movie.Rehydrate(
            id,
            title,
            path,
            format,
            true,
            MovieMetadataFixture.Create(title, PosterUrl),
            EnrichmentStatus.Enriched,
            enrichedAt,
            3,
            EnrichmentFailureCategory.Unknown,
            lastAttemptAt);

        movie.ClearMetadata();

        movie.Metadata.ShouldBeNull();
        State(movie).ShouldBe(new StateSnapshot(id, title, path, format, true, EnrichmentStatus.Enriched, enrichedAt, 3, EnrichmentFailureCategory.Unknown, lastAttemptAt));
    }

    private static StateSnapshot State(Movie movie) =>
        new(
            movie.Id,
            movie.Title,
            movie.Path,
            movie.Format,
            movie.IsInWatchlist,
            movie.Status,
            movie.EnrichedAt,
            movie.EnrichmentAttempts,
            movie.LastFailureCategory,
            movie.LastAttemptAt);

    private sealed record StateSnapshot(
        MovieId Id,
        string Title,
        LibraryPath Path,
        MediaFormat Format,
        bool IsInWatchlist,
        EnrichmentStatus Status,
        DateTimeOffset? EnrichedAt,
        int EnrichmentAttempts,
        EnrichmentFailureCategory? LastFailureCategory,
        DateTimeOffset? LastAttemptAt);
}
