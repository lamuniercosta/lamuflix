using LamuFlix.Core.Domain;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record GetSubtitleTimingQuery(MovieId Id, string TrackId);

public sealed record SubtitleTimingResult(SubtitleTimingState State);
