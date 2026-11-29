using Microsoft.AspNetCore.Mvc;

namespace LamuFlix.Api;

internal static class StreamProblemCatalog
{
    internal const string DirectPlayType = "/problems/stream-direct-play";
    internal const string HlsRequiredType = "/problems/stream-hls-required";
    internal const string PreparingType = "/problems/stream-preparing";
    internal const string BusyType = "/problems/stream-busy";
    internal const string GenerationFailedType = "/problems/stream-generation-failed";
    internal const string NotFoundType = "/problems/stream-not-found";

    internal const string DirectPlayTitle = "Direct play";
    internal const string HlsRequiredTitle = "HLS required";
    internal const string PreparingTitle = "Preparing";
    internal const string BusyTitle = "Stream busy";
    internal const string GenerationFailedTitle = "Stream generation failed";
    internal const string NotFoundTitle = "Stream not found";

    internal const string RetryAfterSeconds = "5";

    internal static ProblemDetails Create(int status, string title, string type) => new()
    {
        Status = status,
        Title = title,
        Type = type,
    };
}
