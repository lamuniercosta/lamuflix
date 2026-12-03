namespace LamuFlix.Api.Endpoints;

// ReSharper disable NotAccessedPositionalProperty.Global // Serialized by System.Text.Json as the frozen wire shape, never read in code
internal sealed record SubtitleTrackDto(
    string Id,
    string Label,
    string Language,
    bool IsDefault,
    string? Provider,
    string? ReleaseName);
// ReSharper restore NotAccessedPositionalProperty.Global
