using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.Infrastructure.Persistence.Records;

public sealed class OutsideLibraryChoiceRecord
{
    public required int TmdbId { get; set; }

    public required OutsideLibraryChoice Choice { get; set; }

    public string? Title { get; set; }

    public int? ReleaseYear { get; set; }

    public string? PosterPath { get; set; }

    public required DateTimeOffset RecordedAtUtc { get; set; }
}
