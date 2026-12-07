namespace LamuFlix.Core.Ports;

public sealed record MarkedTitleRecommendationRequested(int TmdbId, int Attempt);
