using System;
using System.Collections.Generic;
using System.Text;

namespace LamuFlix.UnitTests.Streaming;

// Minimal synthetic Matroska file used by the scan/Cues source tests.
internal static class HlsCuesFixture
{
    public static byte[] Create(double duration)
    {
        var info = Element([0x15, 0x49, 0xA9, 0x66],
        [
            .. Element([0x2A, 0xD7, 0xB1], Ulong(1_000_000UL, 4)),
            .. Element([0x44, 0x89], Double(duration * 1_000)),
        ]);
        var tracks = Element([0x16, 0x54, 0xAE, 0x6B],
            Element([0xAE], [.. Element([0xD7], Ulong(1)), .. Element([0x83], Ulong(1))]));
        var cues = Element([0x1C, 0x53, 0xBB, 0x6B], CuePoints(duration));
        byte[] BuildSeekHead(long position) => Element(
            [0x11, 0x4D, 0x9B, 0x74],
            Element(
                [0x4D, 0xBB],
                [
                    .. Element([0x53, 0xAB], [0x1C, 0x53, 0xBB, 0x6B]),
                    .. Element([0x53, 0xAC], Ulong((ulong)position, 8)),
                ]));
        var headLength = BuildSeekHead(0).Length;
        var seekHead = BuildSeekHead(info.Length + tracks.Length + headLength);
        var header = Element([0x1A, 0x45, 0xDF, 0xA3], Element([0x42, 0x82], Encoding.ASCII.GetBytes("matroska")));
        var segment = new List<byte>([0x18, 0x53, 0x80, 0x67]);
        segment.AddRange([0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
        segment.AddRange(info);
        segment.AddRange(tracks);
        segment.AddRange(seekHead);
        segment.AddRange(cues);
        return [.. header, .. segment];
    }

    private static byte[] CuePoints(double duration)
    {
        var points = new List<byte>();
        var timecode = 0UL;
        while (timecode < (ulong)(duration * 1_000) - 1)
        {
            points.AddRange(Element(
                [0xBB],
                [
                    .. Element([0xB3], Ulong(timecode, 8)),
                    .. Element([0xB7], Element([0xF7], Ulong(1))),
                ]));
            timecode += 2_000;
        }

        return [.. points];
    }

    private static byte[] Element(byte[] id, byte[] payload) => [.. id, .. Size(payload.Length), .. payload];

    private static byte[] Size(long size)
    {
        for (var width = 1; width <= 8; width++)
        {
            if (size <= (1L << (7 * width)) - 2)
            {
                var bytes = new byte[width];
                var remaining = size;
                for (var index = width - 1; index >= 0; index--)
                {
                    bytes[index] = (byte)(remaining & 0xFF);
                    remaining >>= 8;
                }

                bytes[0] |= (byte)(0x80 >> (width - 1));
                return bytes;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(size));
    }

    private static byte[] Ulong(ulong value, int width = 1)
    {
        var bytes = new byte[width];
        for (var index = width - 1; index >= 0; index--)
        {
            bytes[index] = (byte)(value & 0xFF);
            value >>= 8;
        }

        return bytes;
    }

    private static byte[] Double(double value)
    {
        var bytes = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return bytes;
    }
}
