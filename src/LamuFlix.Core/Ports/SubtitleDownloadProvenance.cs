using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Ports;

public sealed record SubtitleDownloadProvenance(
    MovieId MovieId,
    string RelativePath,
    string ProviderId,
    string? ReleaseName,
    string Language,
    bool MatchesMovieHash,
    int? MatchPercent,
    DateTimeOffset DownloadedAtUtc);
