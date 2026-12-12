using System;
using System.Collections.Generic;
using LamuFlix.Core.Domain;

namespace LamuFlix.Infrastructure.Persistence.Records;

public sealed class MovieRecord
{
    public MovieId? Id { get; set; }

    public required string Title { get; set; }

    public required LibraryPath LibraryPath { get; set; }

    public string? LibraryPathKey { get; set; }

    public required MediaFormat Format { get; set; }

    public bool IsInWatchlist { get; set; }

    public bool IsWatched { get; set; }

    public Review Review { get; set; } = Review.None;

    public required EnrichmentStatus Status { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public DateTimeOffset? EnrichedAt { get; set; }

    public int EnrichmentAttempts { get; set; }

    public EnrichmentFailureCategory? EnrichmentFailureCategory { get; set; }

    public DateTimeOffset? LastAttemptAt { get; set; }

    public DateTimeOffset? EnrichmentDeferredUntil { get; set; }

    public string? MetadataTitle { get; set; }

    public Runtime? RuntimeMinutes { get; set; }

    public ReleaseYear? ParsedReleaseYear { get; set; }

    public ReleaseYear? ReleaseYear { get; set; }

    public ImdbRating? ImdbRating { get; set; }

    public ImdbId? ImdbId { get; set; }

    public ImdbId? ManualImdbId { get; set; }

    public int? TmdbId { get; set; }

    public string[]? TmdbCastOrder { get; set; }

    public short? RottenTomatoesRating { get; set; }

    public short? MetaScore { get; set; }

    public string? Plot { get; set; }

    public string? PosterUrl { get; set; }

    public string? TrailerKey { get; set; }

    public int? CollectionId { get; set; }

    public CollectionRecord? Collection { get; set; }

    public ICollection<ActorRecord> Actors { get; } = new HashSet<ActorRecord>();

    public ICollection<DirectorRecord> Directors { get; } = new HashSet<DirectorRecord>();

    public ICollection<GenreRecord> Genres { get; } = new HashSet<GenreRecord>();

    public ICollection<WriterRecord> Writers { get; } = new HashSet<WriterRecord>();

    public ICollection<KeywordRecord> Keywords { get; } = new HashSet<KeywordRecord>();

    public ICollection<ActorRecord> FullCast { get; } = new HashSet<ActorRecord>();

    public ICollection<MovieRecommendationRecord> Recommendations { get; } = new HashSet<MovieRecommendationRecord>();
}
