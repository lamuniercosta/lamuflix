using System;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

internal static class SubtitleTrackFileLookup
{
    public static string ResolveFileName(
        ILibraryFileReader reader,
        MovieId movieId,
        LibraryPath folder,
        string primaryFileName,
        string trackId)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(movieId);

        var sidecars = SubtitleSidecarDiscovery.Discover(primaryFileName, reader.EnumerateFiles(folder));
        var matched = default(string);
        foreach (var sidecar in sidecars)
        {
            if (!string.Equals(SubtitleTrackToken.For(movieId, sidecar.FileName), trackId, StringComparison.Ordinal))
            {
                continue;
            }

            if (matched is not null)
            {
                throw new NotFoundException();
            }

            matched = sidecar.FileName;
        }

        return matched ?? throw new NotFoundException();
    }
}
