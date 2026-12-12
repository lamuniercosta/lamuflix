// ReSharper disable NullableWarningSuppressionIsUsed, RedundantCast
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsKeyframeReaderTests
{
    private static readonly byte[] EbmlId = [0x1A, 0x45, 0xDF, 0xA3];
    private static readonly byte[] DocTypeId = [0x42, 0x82];
    private static readonly byte[] SegmentId = [0x18, 0x53, 0x80, 0x67];
    private static readonly byte[] SeekHeadId = [0x11, 0x4D, 0x9B, 0x74];
    private static readonly byte[] SeekId = [0x4D, 0xBB];
    private static readonly byte[] SeekIdId = [0x53, 0xAB];
    private static readonly byte[] SeekPositionId = [0x53, 0xAC];
    private static readonly byte[] InfoId = [0x15, 0x49, 0xA9, 0x66];
    private static readonly byte[] TimecodeScaleId = [0x2A, 0xD7, 0xB1];
    private static readonly byte[] DurationId = [0x44, 0x89];
    private static readonly byte[] TracksId = [0x16, 0x54, 0xAE, 0x6B];
    private static readonly byte[] TrackEntryId = [0xAE];
    private static readonly byte[] TrackNumberId = [0xD7];
    private static readonly byte[] TrackTypeId = [0x83];
    private static readonly byte[] CuesId = [0x1C, 0x53, 0xBB, 0x6B];
    private static readonly byte[] CuePointId = [0xBB];
    private static readonly byte[] ClusterId = [0x1F, 0x43, 0xB6, 0x75];
    private static readonly byte[] CueTimeId = [0xB3];
    private static readonly byte[] CueTrackPositionsId = [0xB7];
    private static readonly byte[] CueTrackId = [0xF7];

    public static TheoryData<int> VintWidths => new() { 1, 2, 3, 4, 5, 6, 7, 8 };

    [Fact]
    public void TryRead_ChainedSeekHeadWithCuesAtEnd_ReadsKeyframesAndDuration()
    {
        // arrange
        var info = Info(1_000_000, 8);
        var tracks = Tracks();
        var cues = Cues(1, 0, 2, 4, 6);
        var headLength = SeekHeadEntry(SeekHeadId, 0).Length;
        var secondHead = SeekHeadEntry(CuesId, info.Length + tracks.Length + headLength + headLength);
        var firstHead = SeekHeadEntry(SeekHeadId, info.Length + tracks.Length + headLength);
        var bytes = FileWith(info, tracks, [.. firstHead, .. secondHead, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index.ShouldNotBeNull();
        result.Index!.Keyframes.ShouldBe([0, 2, 4, 6], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_DirectCuesSeekAtStart_ReadsIndex()
    {
        // arrange
        var info = Info(1_000_000, 6);
        var tracks = Tracks();
        var cues = Cues(1, 0, 3, 5);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 3, 5], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_MissingCues_ReturnsUnusable()
    {
        // arrange
        var bytes = FileWith(Info(1_000_000, 6), Tracks(), []);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.MissingCues);
        result.Index.ShouldBeNull();
    }

    [Fact]
    public void TryRead_CuesForAudioTrackOnly_ReturnsNoVideoCue()
    {
        // arrange
        var info = Info(1_000_000, 6);
        var tracks = Tracks();
        var cues = Cues(2, 0, 2);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.NoVideoCue);
    }

    [Fact]
    public void TryRead_OversizeCueGap_ReturnsUnusable()
    {
        // arrange
        var info = Info(1_000_000, 30);
        var tracks = Tracks();
        var cues = Cues(1, 0, 25);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.UnusableBounds);
    }

    [Fact]
    public void TryRead_NaNDuration_ReturnsUnusable()
    {
        // arrange
        var info = Info(1_000_000, double.NaN);
        var tracks = Tracks();
        var cues = Cues(1, 0, 2, 4);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.UnusableBounds);
    }

    [Fact]
    public void TryRead_TailGapOverTwentySeconds_ReturnsUnusable()
    {
        // arrange
        var info = Info(1_000_000, 30);
        var tracks = Tracks();
        var cues = Cues(1, 0, 2);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.UnusableBounds);
    }

    [Fact]
    public void TryRead_TruncatedCuesElement_ReturnsInvalid()
    {
        // arrange
        var info = Info(1_000_000, 8);
        var tracks = Tracks();
        var cues = Cues(1, 0, 2, 4, 6);
        var head = CuesSeekHead(info, tracks);
        var complete = FileWith(info, tracks, [.. head, .. cues]);
        var bytes = complete[..^3];

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Invalid);
    }

    [Theory]
    [MemberData(nameof(VintWidths))]
    public void TryRead_SizeVintsFromOneToEightBytes_ReadsIndex(int width)
    {
        // arrange
        var info = Info(1_000_000, 6, sizeWidth: width);
        var tracks = Tracks(sizeWidth: width);
        var cues = CuesWithWidth(1, width, 0, 2, 4);
        var headLength = SeekHeadEntry(CuesId, 0, width: width).Length;
        var head = SeekHeadEntry(CuesId, info.Length + tracks.Length + headLength, width: width);
        var bytes = FileWith(info, tracks, [.. head, .. cues], sizeWidth: width);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_UnknownCuesSize_ReadsToEndOfFile()
    {
        // arrange
        var info = Info(1_000_000, 6);
        var tracks = Tracks();
        var cues = Element(CuesId, CuePoints(1, 1_000_000, 0, 2, 4), unknown: true);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_NonDefaultTimecodeScale_ScalesCuesAndDuration()
    {
        // arrange
        var info = Info(100_000, 60);
        var tracks = Tracks();
        var cues = CuesAtScale(1, 100_000, 0, 20, 40, 50);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 20, 40, 50], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(60, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_MultipleCueTrackPositions_PrefersVideoTrack()
    {
        // arrange
        var info = Info(1_000_000, 6);
        var tracks = Tracks();
        var audioPositions = Element(CueTrackPositionsId, Uint(CueTrackId, 2));
        var videoPositions = Element(CueTrackPositionsId, Uint(CueTrackId, 1));
        var points = new List<byte>();
        foreach (var timecode in new ulong[] { 0, 2_000, 4_000 })
        {
            var cue = Element(CuePointId, [.. Uint(CueTimeId, timecode, width: 8), .. audioPositions, .. videoPositions]);
            points.AddRange(cue);
        }

        var cues = Element(CuesId, [.. points]);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_OutOfOrderAndDuplicatedCues_SortsAndDeduplicates()
    {
        // arrange
        var info = Info(1_000_000, 8);
        var tracks = Tracks();
        var cues = Cues(1, 4, 0, 0, 2, 6);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 2, 4, 6], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_NonZeroFirstCueWithinOneSecond_KeepsSourceOrigin()
    {
        // arrange
        var info = Info(1_000_000, 6);
        var tracks = Tracks();
        var cues = Cues(1, 0.5, 2, 4);
        var head = CuesSeekHead(info, tracks);
        var bytes = FileWith(info, tracks, [.. head, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes[0].ShouldBe(0.5, 0.000001);
    }

    [Fact]
    public void TryRead_DeclaredCuesOver32MiB_ReturnsInvalid()
    {
        // arrange
        var declared = Element(CuesId, [0x00], overrideSize: 33 * 1024 * 1024);
        var bytes = FileWith(Info(1_000_000, 6), Tracks(), declared);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Invalid);
    }

    [Fact]
    public void TryRead_SegmentAndClusterOver32MiB_ReadsIndex()
    {
        // arrange
        var info = Info(1_000_000, 8);
        var tracks = Tracks();
        var cues = Cues(1, 0, 2, 4, 6);
        var cluster = Element(ClusterId, new byte[(32 * 1024 * 1024) + 1]);
        var bytes = LargeFileWith(info, tracks, [.. cluster, .. cues]);

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 2, 4, 6], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_WrongDocType_ReturnsInvalid()
    {
        // arrange
        var bytes = FileWith(Info(1_000_000, 6), Tracks(), [], docType: "other");

        // act
        var result = MatroskaCuesReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(CuesReadStatus.Invalid);
    }

    private static byte[] FileWith(
        byte[] info,
        byte[] tracks,
        byte[] segmentContent,
        int sizeWidth = 1,
        string docType = "matroska")
    {
        var header = Element(
            EbmlId,
            [.. Element(DocTypeId, Encoding.ASCII.GetBytes(docType), sizeWidth: sizeWidth)],
            sizeWidth: sizeWidth);
        var segment = new List<byte>(SegmentId);
        segment.AddRange(Size(0, 8, unknown: true));
        segment.AddRange(info);
        segment.AddRange(tracks);
        segment.AddRange(segmentContent);
        return [.. header, .. segment];
    }

    private static byte[] LargeFileWith(byte[] info, byte[] tracks, byte[] segmentContent)
    {
        var header = Element(EbmlId, [.. Element(DocTypeId, Encoding.ASCII.GetBytes("matroska"))]);
        var segment = new List<byte>(SegmentId);
        segment.AddRange(Size(info.Length + tracks.Length + segmentContent.Length, 8));
        segment.AddRange(info);
        segment.AddRange(tracks);
        segment.AddRange(segmentContent);
        return [.. header, .. segment];
    }

    private static byte[] Info(long scale, double seconds, int sizeWidth = 1) =>
        Element(
            InfoId,
            [
                .. Uint(TimecodeScaleId, (ulong)scale, width: 8, sizeWidth: sizeWidth),
                .. Float(DurationId, seconds * 1_000_000_000 / scale, sizeWidth: sizeWidth),
            ],
            sizeWidth: sizeWidth);

    private static byte[] Tracks(int sizeWidth = 1) =>
        Element(
            TracksId,
            Element(
                TrackEntryId,
                [
                    .. Uint(TrackNumberId, 1, sizeWidth: sizeWidth),
                    .. Uint(TrackTypeId, 1, sizeWidth: sizeWidth),
                ],
                sizeWidth: sizeWidth),
            sizeWidth: sizeWidth);

    private static byte[] CuesSeekHead(byte[] info, byte[] tracks) =>
        SeekHeadEntry(CuesId, info.Length + tracks.Length + SeekHeadEntry(CuesId, 0).Length);

    private static byte[] SeekHeadEntry(byte[] targetId, long position, int width = 8)
    {
        var seek = Element(
            SeekId,
            [
                .. Element(SeekIdId, targetId),
                .. Element(SeekPositionId, UintValue((ulong)position, width)),
            ]);
        return Element(SeekHeadId, seek);
    }

    private static byte[] Cues(int track, params double[] seconds) => CuesWithWidth(track, 1, seconds);

    private static byte[] CuesWithWidth(int track, int width, params double[] seconds) =>
        Element(CuesId, CuePoints(track, 1_000_000, seconds), sizeWidth: width);

    private static byte[] CuesAtScale(int track, long scale, params double[] seconds) =>
        Element(CuesId, CuePoints(track, scale, seconds));

    private static byte[] CuePoints(int track, long scale, params double[] seconds)
    {
        var points = new List<byte>();
        foreach (var second in seconds)
        {
            var timecode = (ulong)(second * 1_000_000_000 / scale);
            points.AddRange(Element(
                CuePointId,
                [
                    .. Uint(CueTimeId, timecode, width: 8),
                    .. Element(CueTrackPositionsId, Uint(CueTrackId, (ulong)track)),
                ]));
        }

        return [.. points];
    }

    private static byte[] Element(
        byte[] id,
        byte[] payload,
        int sizeWidth = 1,
        bool unknown = false,
        long? overrideSize = null)
    {
        var size = Size(overrideSize ?? payload.Length, sizeWidth, unknown);
        return [.. id, .. size, .. payload];
    }

    private static byte[] Size(long size, int width = 1, bool unknown = false)
    {
        for (var candidate = width; candidate <= 8; candidate++)
        {
            var maximum = (1L << (7 * candidate)) - 2;
            if (unknown || size <= maximum)
            {
                return Vint(size, candidate, unknown);
            }
        }

        throw new ArgumentOutOfRangeException(nameof(size));
    }

    private static byte[] Uint(byte[] id, ulong value, int width = 1, int sizeWidth = 1) =>
        Element(id, UintValue(value, width), sizeWidth: sizeWidth);

    private static byte[] UintValue(ulong value, int width)
    {
        var bytes = new byte[width];
        for (var index = width - 1; index >= 0; index--)
        {
            bytes[index] = (byte)(value & 0xFF);
            value >>= 8;
        }

        return bytes;
    }

    private static byte[] Float(byte[] id, double value, int sizeWidth = 1)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return Element(id, bytes, sizeWidth: sizeWidth);
    }

    private static byte[] Vint(long value, int width, bool unknown)
    {
        var bytes = new byte[width];
        if (unknown)
        {
            for (var index = 0; index < width; index++)
            {
                bytes[index] = 0xFF;
            }

            bytes[0] = (byte)(0xFF >> (width - 1));
            return bytes;
        }

        var remaining = value;
        for (var index = width - 1; index >= 0; index--)
        {
            bytes[index] = (byte)(remaining & 0xFF);
            remaining >>= 8;
        }

        bytes[0] |= (byte)(0x80 >> (width - 1));
        return bytes;
    }
}
