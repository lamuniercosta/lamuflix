using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsPlaylistPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Build_AlwaysEmitsCompleteVodPlaylist(float[] gaps, uint tailSeconds)
    {
        var keyframes = Normalize(gaps);
        var tail = 0.5 + (tailSeconds % 20);
        var duration = keyframes[^1] + tail;
        var index = new KeyframeIndex(keyframes, duration);

        var playlist = HlsPlaylistBuilder.Build(index);

        var segmentCount = playlist.Split("seg-", StringSplitOptions.None).Length - 1;
        return playlist.StartsWith("#EXTM3U", StringComparison.Ordinal)
            && playlist.Contains("#EXT-X-PLAYLIST-TYPE:VOD", StringComparison.Ordinal)
            && playlist.Contains("#EXT-X-MAP:URI=\"init.mp4\"", StringComparison.Ordinal)
            && playlist.TrimEnd().EndsWith("#EXT-X-ENDLIST", StringComparison.Ordinal)
            && segmentCount == index.Count
            && playlist.Contains(
                "#EXT-X-TARGETDURATION:" + ExpectedTarget(index).ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal)
            && !playlist.Contains("://", StringComparison.Ordinal);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool For_RoutingIsCaseInsensitive(string codec)
    {
        var lower = HlsCodecRouting.For(codec.ToLowerInvariant());
        var upper = HlsCodecRouting.For(codec.ToUpperInvariant());

        return lower == upper;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compute_SourceVersionIsDeterministicAndDistinct(int seed, int other)
    {
        var first = SourceVersionIdentity.Compute("path", seed, 100L);
        var same = SourceVersionIdentity.Compute("path", seed, 100L);
        var different = SourceVersionIdentity.Compute("other", other, 200L);

        return first == same && (seed == other || first != different);
    }

    private static List<double> Normalize(float[] gaps)
    {
        var keyframes = new List<double> { 0 };
        foreach (var gap in gaps.Take(24))
        {
            if (float.IsFinite(gap))
            {
                keyframes.Add(keyframes[^1] + 0.5 + (Math.Abs(gap) % 18));
            }
        }

        return keyframes;
    }

    private static int ExpectedTarget(KeyframeIndex index)
    {
        var target = 0;
        for (var segment = 0; segment < index.Count; segment++)
        {
            target = Math.Max(target, (int)Math.Ceiling(index.End(segment) - index.Start(segment)));
        }

        return target;
    }
}
