using System;
using System.Globalization;
using System.Text;

namespace LamuFlix.Infrastructure.Streaming;

public enum HlsCodecRoute
{
    Hls,
    Direct,
    KeepExisting,
}

internal static class HlsCodecRouting
{
    public static HlsCodecRoute For(string codec) => codec.ToLowerInvariant() switch
    {
        "ac3" or "eac3" or "dts" => HlsCodecRoute.Hls,
        "aac" or "mp3" or "opus" or "vorbis" => HlsCodecRoute.Direct,
        _ => HlsCodecRoute.KeepExisting,
    };
}

internal static class HlsPlaylistBuilder
{
    public static string Build(KeyframeIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (index.Count == 0 || index.Duration <= 0)
        {
            throw new ArgumentException("A keyframe index needs at least one cue and a duration.", nameof(index));
        }

        var targetDuration = 0;
        for (var segment = 0; segment < index.Count; segment++)
        {
            targetDuration = Math.Max(targetDuration, (int)Math.Ceiling(index.End(segment) - index.Start(segment)));
        }

        var builder = new StringBuilder();
        builder.Append("#EXTM3U\n");
        builder.Append("#EXT-X-VERSION:7\n");
        builder.Append("#EXT-X-TARGETDURATION:")
            .Append(targetDuration.ToString(CultureInfo.InvariantCulture))
            .Append('\n');
        builder.Append("#EXT-X-MEDIA-SEQUENCE:0\n");
        builder.Append("#EXT-X-PLAYLIST-TYPE:VOD\n");
        builder.Append("#EXT-X-MAP:URI=\"init.mp4\"\n");
        for (var segment = 0; segment < index.Count; segment++)
        {
            builder.Append("#EXTINF:")
                .Append((index.End(segment) - index.Start(segment)).ToString("0.###", CultureInfo.InvariantCulture))
                .Append(",\nseg-")
                .Append(segment.ToString(CultureInfo.InvariantCulture))
                .Append(".m4s\n");
        }

        builder.Append("#EXT-X-ENDLIST\n");
        return builder.ToString();
    }
}
