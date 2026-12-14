using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Features.Subtitles;

// ReSharper disable once NotAccessedPositionalProperty.Global - DEV-501 retains this command pending a separate removal decision.
public sealed record PrepareSubtitleCommand(MovieId Id);
