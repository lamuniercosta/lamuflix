using System;

namespace LamuFlix.Infrastructure.Persistence.Records;

public sealed class SubtitleDownloadRecord
{
    public required int MovieId { get; set; }

    public required string RelativePath { get; set; }

    public required string ProviderId { get; set; }

    public string? ReleaseName { get; set; }

    public required string Language { get; set; }

    public required bool MatchesMovieHash { get; set; }

    public int? MatchPercent { get; set; }

    public required DateTimeOffset DownloadedAtUtc { get; set; }
}
