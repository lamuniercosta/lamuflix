using System;

namespace LamuFlix.Core.Features.Subtitles;

public static class SubtitleDownloadPath
{
    public static string Canonicalize(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return relativePath.Replace('\\', '/');
    }
}
