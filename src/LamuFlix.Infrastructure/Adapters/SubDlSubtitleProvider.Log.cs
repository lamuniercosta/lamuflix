using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Adapters;

public sealed partial class SubDlSubtitleProvider
{
    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Warning,
            Message = "Subtitle provider refused an archive redirect for reason {Reason}.")]
        public static partial void RefusedRedirect(ILogger logger, string reason);
    }
}
