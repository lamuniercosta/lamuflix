using System.Collections.Generic;
using System.Globalization;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsPlaylistBuilderTests
{
    public static TheoryData<string, HlsCodecRoute> CodecRoutes => new()
    {
        { "ac3", HlsCodecRoute.Hls },
        { "AC3", HlsCodecRoute.Hls },
        { "eac3", HlsCodecRoute.Hls },
        { "dts", HlsCodecRoute.Hls },
        { "aac", HlsCodecRoute.Direct },
        { "mp3", HlsCodecRoute.Direct },
        { "opus", HlsCodecRoute.Direct },
        { "vorbis", HlsCodecRoute.Direct },
        { "truehd", HlsCodecRoute.KeepExisting },
        { "flac", HlsCodecRoute.KeepExisting },
    };

    [Fact]
    public void Build_CompleteVodPlaylist_StartsAtZeroAndEndsWithEndlist()
    {
        // arrange
        var index = new KeyframeIndex([0, 2, 4, 6], 8);

        // act
        var playlist = HlsPlaylistBuilder.Build(index);

        // assert
        playlist.ShouldStartWith("#EXTM3U");
        playlist.ShouldContain("#EXT-X-VERSION:7");
        playlist.ShouldContain("#EXT-X-TARGETDURATION:2");
        playlist.ShouldContain("#EXT-X-PLAYLIST-TYPE:VOD");
        playlist.ShouldContain("#EXT-X-MEDIA-SEQUENCE:0");
        playlist.ShouldContain("#EXT-X-MAP:URI=\"init.mp4\"");
        playlist.ShouldContain("#EXTINF:2,\nseg-0.m4s");
        playlist.ShouldContain("#EXTINF:2,\nseg-1.m4s");
        playlist.ShouldContain("#EXTINF:2,\nseg-3.m4s");
        playlist.TrimEnd().ShouldEndWith("#EXT-X-ENDLIST");
        playlist.ShouldNotContain("http://");
        playlist.ShouldNotContain("file://");
    }

    [Fact]
    public void Build_NonZeroFirstCue_UsesZeroOriginAndTailToDuration()
    {
        // arrange
        var index = new KeyframeIndex([0.5, 2.5, 5.25], 7.75);

        // act
        var playlist = HlsPlaylistBuilder.Build(index);

        // assert
        playlist.ShouldContain("#EXTINF:2.5,\nseg-0.m4s");
        playlist.ShouldContain("#EXTINF:2.75,\nseg-1.m4s");
        playlist.ShouldContain("#EXTINF:2.5,\nseg-2.m4s");
        playlist.ShouldContain("#EXT-X-TARGETDURATION:3");
    }

    [Fact]
    public void Build_UnderNonInvariantCulture_UsesInvariantNumbers()
    {
        // arrange
        var original = CultureInfo.CurrentCulture;
        var index = new KeyframeIndex([0, 2.5, 5], 7.5);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");

            // act
            var playlist = HlsPlaylistBuilder.Build(index);

            // assert
            playlist.ShouldContain("#EXTINF:2.5,\nseg-0.m4s");
            playlist.ShouldContain("#EXT-X-TARGETDURATION:3");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Build_LongPlaylist_DoesNotCapSegmentCount()
    {
        // arrange
        var keyframes = new List<double>();
        for (var index = 0; index < 2000; index++)
        {
            keyframes.Add(index * 2.0);
        }

        // act
        var playlist = HlsPlaylistBuilder.Build(new KeyframeIndex(keyframes, 4000));

        // assert
        playlist.ShouldContain("seg-1999.m4s");
    }

    [Theory]
    [MemberData(nameof(CodecRoutes))]
    public void For_KnownCodecs_RoutesByFamily(string codec, HlsCodecRoute expected)
    {
        // act
        var route = HlsCodecRouting.For(codec);

        // assert
        route.ShouldBe(expected);
    }
}
