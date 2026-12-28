using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LamuFlix.Infrastructure.Streaming;

// Minimal EBML/Matroska reader: it only touches the elements named by the DEV-575 Q1 ruling.
// All tables are static spans produced on demand; nothing mutable is initialized in static state.
internal static class MatroskaCuesReader
{
    private const long MaxCuesBytes = 32L * 1024 * 1024;
    private const double MaxCueGapSeconds = 20;
    private const double MaxFirstCueSeconds = 1;

    private static ReadOnlySpan<byte> EbmlId => [0x1A, 0x45, 0xDF, 0xA3];
    private static ReadOnlySpan<byte> DocTypeId => [0x42, 0x82];
    private static ReadOnlySpan<byte> SegmentId => [0x18, 0x53, 0x80, 0x67];
    private static ReadOnlySpan<byte> SeekHeadId => [0x11, 0x4D, 0x9B, 0x74];
    private static ReadOnlySpan<byte> SeekId => [0x4D, 0xBB];
    private static ReadOnlySpan<byte> SeekIdId => [0x53, 0xAB];
    private static ReadOnlySpan<byte> SeekPositionId => [0x53, 0xAC];
    private static ReadOnlySpan<byte> InfoId => [0x15, 0x49, 0xA9, 0x66];
    private static ReadOnlySpan<byte> TimecodeScaleId => [0x2A, 0xD7, 0xB1];
    private static ReadOnlySpan<byte> DurationId => [0x44, 0x89];
    private static ReadOnlySpan<byte> TracksId => [0x16, 0x54, 0xAE, 0x6B];
    private static ReadOnlySpan<byte> TrackEntryId => [0xAE];
    private static ReadOnlySpan<byte> TrackNumberId => [0xD7];
    private static ReadOnlySpan<byte> TrackTypeId => [0x83];
    private static ReadOnlySpan<byte> CuesId => [0x1C, 0x53, 0xBB, 0x6B];
    private static ReadOnlySpan<byte> ClusterId => [0x1F, 0x43, 0xB6, 0x75];
    private static ReadOnlySpan<byte> CuePointId => [0xBB];
    private static ReadOnlySpan<byte> CueTimeId => [0xB3];
    private static ReadOnlySpan<byte> CueTrackPositionsId => [0xB7];
    private static ReadOnlySpan<byte> CueTrackId => [0xF7];

    public static CuesReadResult TryRead(IEbmlByteSource source)
    {
        try
        {
            var cursor = new Cursor(source);
            return ReadIndex(cursor);
        }
        catch (Exception exception) when (exception is IOException or ArgumentException
            or OverflowException or IndexOutOfRangeException)
        {
            return CuesReadResult.Fail(CuesReadStatus.Invalid, "Malformed EBML data.");
        }
    }

    private static CuesReadResult ReadIndex(Cursor cursor)
    {
        if (!TryReadSegment(cursor, out var segment))
        {
            return CuesReadResult.Fail(CuesReadStatus.Invalid, "Missing or invalid EBML header.");
        }

        if (!TryScanSegment(cursor, segment, out var facts, out var failure))
        {
            return failure;
        }

        return ReadCues(cursor, segment, facts);
    }

    private static bool TryReadSegment(Cursor cursor, out Element segment)
    {
        segment = default;
        if (!cursor.TryReadElement(0, cursor.Length, out var header)
            || !header.Id.SequenceEqual(EbmlId)
            || !TryReadDocType(cursor, header))
        {
            return false;
        }

        if (!cursor.TryReadElement(header.End, cursor.Length, out segment)
            || !segment.Id.SequenceEqual(SegmentId))
        {
            segment = default;
            return false;
        }

        return true;
    }

    private static bool TryScanSegment(
        Cursor cursor,
        Element segment,
        out SegmentFacts facts,
        out CuesReadResult failure)
    {
        facts = new SegmentFacts();
        failure = CuesReadResult.Fail(CuesReadStatus.Invalid, string.Empty);
        var position = segment.DataStart;
        while (position < segment.End)
        {
            if (!cursor.TryReadElement(position, segment.End, out var element))
            {
                failure = CuesReadResult.Fail(CuesReadStatus.Invalid, "Element overruns EOF.");
                return false;
            }

            if (!ApplySegmentElement(cursor, element, ref facts, ref failure))
            {
                return false;
            }

            if (facts.FirstSeekHead is not null
                && (element.Id.AsSpan().SequenceEqual(ClusterId)
                    || facts.Duration is not null && facts.VideoTrack is not null))
            {
                break;
            }

            position = element.End;
        }

        if (facts.TimecodeScale <= 0 || facts.Duration is null || facts.VideoTrack is null)
        {
            failure = CuesReadResult.Fail(CuesReadStatus.UnusableBounds, "Missing Info or video track.");
            return false;
        }

        return true;
    }

    private static bool ApplySegmentElement(
        Cursor cursor,
        Element element,
        ref SegmentFacts facts,
        ref CuesReadResult failure)
    {
        if (element.Id.SequenceEqual(SeekHeadId) && facts.FirstSeekHead is null)
        {
            facts.FirstSeekHead = element.Offset;
            return true;
        }

        if (element.Id.SequenceEqual(InfoId))
        {
            if (!TryReadInfo(cursor, element, facts))
            {
                failure = CuesReadResult.Fail(CuesReadStatus.Invalid, "Invalid Info element.");
                return false;
            }

            return true;
        }

        if (element.Id.SequenceEqual(TracksId))
        {
            facts.VideoTrack = TryReadVideoTrack(cursor, element);
        }
        else if (element.Id.SequenceEqual(CuesId))
        {
            facts.FallbackCues = element.Offset;
        }

        return true;
    }

    private static CuesReadResult ReadCues(Cursor cursor, Element segment, SegmentFacts facts)
    {
        if (facts.VideoTrack is not { } videoTrack || facts.Duration is not { } duration)
        {
            return CuesReadResult.Fail(CuesReadStatus.UnusableBounds, "Missing Info or video track.");
        }

        var cuesOffset = FindCuesOffset(cursor, segment, facts.FirstSeekHead) ?? facts.FallbackCues;
        if (cuesOffset is null)
        {
            return CuesReadResult.Fail(CuesReadStatus.MissingCues, "No Cues element.");
        }

        if (!cursor.TryReadElement(cuesOffset.Value, segment.End, out var cues)
            || !cues.Id.SequenceEqual(CuesId)
            || cues.Size > MaxCuesBytes)
        {
            return CuesReadResult.Fail(CuesReadStatus.Invalid, "Invalid or oversize Cues.");
        }

        if (!TryReadCueTimes(cursor, cues, videoTrack, out var rawTimes))
        {
            return CuesReadResult.Fail(CuesReadStatus.Invalid, "Invalid CuePoint.");
        }

        if (rawTimes.Count == 0)
        {
            return CuesReadResult.Fail(CuesReadStatus.NoVideoCue, "No cue for the video track.");
        }

        var scale = facts.TimecodeScale / 1_000_000_000d;
        var keyframes = rawTimes
            .Select(value => value * scale)
            .Where(value => value >= 0)
            .Distinct()
            .OrderBy(value => value)
            .ToArray();
        var totalDuration = duration * scale;
        return ValidateBounds(keyframes, totalDuration);
    }

    private static CuesReadResult ValidateBounds(double[] keyframes, double totalDuration)
    {
        if (keyframes[0] > MaxFirstCueSeconds || !double.IsFinite(totalDuration) || totalDuration <= keyframes[^1])
        {
            return CuesReadResult.Fail(CuesReadStatus.UnusableBounds, "Cues do not cover the movie.");
        }

        for (var index = 1; index < keyframes.Length; index++)
        {
            if (keyframes[index] - keyframes[index - 1] > MaxCueGapSeconds)
            {
                return CuesReadResult.Fail(CuesReadStatus.UnusableBounds, "Cue gap is too large.");
            }
        }

        return totalDuration - keyframes[^1] > MaxCueGapSeconds
            ? CuesReadResult.Fail(CuesReadStatus.UnusableBounds, "Tail gap is too large.")
            : new CuesReadResult(CuesReadStatus.Ok, new KeyframeIndex(keyframes, totalDuration), string.Empty);
    }

    private static bool TryReadDocType(Cursor cursor, Element header)
    {
        var position = header.DataStart;
        while (position < header.End)
        {
            if (!cursor.TryReadElement(position, header.End, out var element))
            {
                return false;
            }

            if (!element.Id.SequenceEqual(DocTypeId))
            {
                position = element.End;
                continue;
            }

            if (element.Size is < 1 or > 32)
            {
                return false;
            }

            var bytes = cursor.ReadBytes(element.DataStart, (int)element.Size);
            var docType = System.Text.Encoding.ASCII.GetString(bytes);
            return docType is "matroska" or "webm";
        }

        return false;
    }

    private static long? FindCuesOffset(Cursor cursor, Element segment, long? firstSeekHead)
    {
        var seekHeadOffset = firstSeekHead;
        for (var hop = 0; hop < 2 && seekHeadOffset is not null; hop++)
        {
            if (!cursor.TryReadElement(seekHeadOffset.Value, segment.End, out var seekHead)
                || !seekHead.Id.SequenceEqual(SeekHeadId))
            {
                return null;
            }

            long? cues = null;
            long? nextHead = null;
            var position = seekHead.DataStart;
            while (position < seekHead.End)
            {
                if (!cursor.TryReadElement(position, seekHead.End, out var seek))
                {
                    return cues;
                }

                if (!seek.Id.SequenceEqual(SeekId))
                {
                    position = seek.End;
                    continue;
                }

                if (!TryReadSeek(cursor, seek, out var id, out var target))
                {
                    return null;
                }

                if (id.SequenceEqual(CuesId))
                {
                    cues = segment.DataStart + target;
                }
                else if (id.SequenceEqual(SeekHeadId) && nextHead is null)
                {
                    nextHead = segment.DataStart + target;
                }

                position = seek.End;
            }

            if (cues is not null)
            {
                return cues;
            }

            seekHeadOffset = nextHead;
        }

        return null;
    }

    private static bool TryReadSeek(Cursor cursor, Element seek, out byte[] id, out long target)
    {
        id = [];
        target = 0;
        var position = seek.DataStart;
        while (position < seek.End)
        {
            if (!cursor.TryReadElement(position, seek.End, out var child))
            {
                return false;
            }

            if (child.Id.SequenceEqual(SeekIdId))
            {
                id = cursor.ReadBytes(child.DataStart, (int)Math.Min(child.Size, 8));
            }
            else if (child.Id.SequenceEqual(SeekPositionId))
            {
                target = (long)ReadUnsigned(cursor, child);
            }

            position = child.End;
        }

        return id.Length > 0;
    }

    private static bool TryReadInfo(Cursor cursor, Element info, SegmentFacts facts)
    {
        var position = info.DataStart;
        while (position < info.End)
        {
            if (!cursor.TryReadElement(position, info.End, out var child))
            {
                return false;
            }

            if (child.Id.SequenceEqual(TimecodeScaleId))
            {
                facts.TimecodeScale = (long)ReadUnsigned(cursor, child);
            }
            else if (child.Id.SequenceEqual(DurationId))
            {
                facts.Duration = ReadFloatingPoint(cursor, child);
            }

            position = child.End;
        }

        return true;
    }

    private static ulong? TryReadVideoTrack(Cursor cursor, Element tracks)
    {
        var position = tracks.DataStart;
        while (position < tracks.End)
        {
            if (!cursor.TryReadElement(position, tracks.End, out var entry))
            {
                return null;
            }

            if (!entry.Id.SequenceEqual(TrackEntryId))
            {
                position = entry.End;
                continue;
            }

            ulong? number = null;
            ulong? type = null;
            var childPosition = entry.DataStart;
            while (childPosition < entry.End)
            {
                if (!cursor.TryReadElement(childPosition, entry.End, out var child))
                {
                    return null;
                }

                if (child.Id.SequenceEqual(TrackNumberId))
                {
                    number = ReadUnsigned(cursor, child);
                }
                else if (child.Id.SequenceEqual(TrackTypeId))
                {
                    type = ReadUnsigned(cursor, child);
                }

                childPosition = child.End;
            }

            if (type == 1 && number is not null)
            {
                return number;
            }

            position = entry.End;
        }

        return null;
    }

    private static bool TryReadCueTimes(
        Cursor cursor,
        Element cues,
        ulong videoTrack,
        out List<ulong> times)
    {
        times = [];
        var position = cues.DataStart;
        while (position < cues.End)
        {
            if (!cursor.TryReadElement(position, cues.End, out var point))
            {
                return false;
            }

            if (!point.Id.SequenceEqual(CuePointId))
            {
                position = point.End;
                continue;
            }

            ulong? time = null;
            var hasVideo = false;
            var childPosition = point.DataStart;
            while (childPosition < point.End)
            {
                if (!cursor.TryReadElement(childPosition, point.End, out var child))
                {
                    return false;
                }

                if (child.Id.SequenceEqual(CueTimeId))
                {
                    time = ReadUnsigned(cursor, child);
                }
                else if (child.Id.SequenceEqual(CueTrackPositionsId)
                    && TryReadCueTrack(cursor, child, out var track)
                    && track == videoTrack)
                {
                    hasVideo = true;
                }

                childPosition = child.End;
            }

            if (time is not null && hasVideo)
            {
                times.Add(time.Value);
            }

            position = point.End;
        }

        return true;
    }

    private static bool TryReadCueTrack(Cursor cursor, Element positions, out ulong track)
    {
        track = 0;
        var position = positions.DataStart;
        while (position < positions.End)
        {
            if (!cursor.TryReadElement(position, positions.End, out var child))
            {
                return false;
            }

            if (child.Id.SequenceEqual(CueTrackId))
            {
                track = ReadUnsigned(cursor, child);
                return true;
            }

            position = child.End;
        }

        return false;
    }

    private static ulong ReadUnsigned(Cursor cursor, Element element)
    {
        if (element.Size is < 1 or > 8)
        {
            throw new ArgumentException("Invalid unsigned integer width.");
        }

        var bytes = cursor.ReadBytes(element.DataStart, (int)element.Size);
        ulong value = 0;
        foreach (var current in bytes)
        {
            value = (value << 8) | current;
        }

        return value;
    }

    private static double ReadFloatingPoint(Cursor cursor, Element element)
    {
        var bytes = cursor.ReadBytes(element.DataStart, (int)element.Size);
        return bytes.Length switch
        {
            4 => BinaryPrimitives.ReadSingleBigEndian(bytes),
            8 => BinaryPrimitives.ReadDoubleBigEndian(bytes),
            _ => throw new ArgumentException("Invalid floating point width."),
        };
    }

    private readonly record struct Element(byte[] Id, long Offset, long DataStart, long Size, long End);

    private sealed class SegmentFacts
    {
        public long? FirstSeekHead { get; set; }

        public long? FallbackCues { get; set; }

        public long TimecodeScale { get; set; } = 1_000_000;

        public double? Duration { get; set; }

        public ulong? VideoTrack { get; set; }
    }

    private sealed class Cursor(IEbmlByteSource source)
    {
        public long Length => source.Length;

        public byte[] ReadBytes(long offset, int count)
        {
            var bytes = new byte[count];
            var read = source.Read(offset, bytes);
            if (read != count)
            {
                throw new IOException("Truncated EBML element.");
            }

            return bytes;
        }

        public bool TryReadElement(long offset, long limit, out Element element)
        {
            element = default;
            if (offset < 0 || offset >= limit || limit > Length)
            {
                return false;
            }

            if (!TryReadId(offset, limit, out var id, out var sizeOffset)
                || !TryReadSize(sizeOffset, limit, id, out var dataStart, out var size))
            {
                return false;
            }

            var end = dataStart + size;
            if (end > limit || end < dataStart)
            {
                return false;
            }

            element = new Element(id, offset, dataStart, size, end);
            return true;
        }

        private bool TryReadId(long offset, long limit, out byte[] id, out long sizeOffset)
        {
            id = [];
            sizeOffset = 0;
            Span<byte> firstBuffer = stackalloc byte[1];
            if (source.Read(offset, firstBuffer) != 1 || firstBuffer[0] == 0)
            {
                return false;
            }

            var width = VintWidth(firstBuffer[0]);
            if (width is < 1 or > 4 || offset + width > limit)
            {
                return false;
            }

            id = ReadBytes(offset, width);
            id[0] = firstBuffer[0];
            sizeOffset = offset + width;
            return true;
        }

        private bool TryReadSize(
            long sizeOffset,
            long limit,
            byte[] id,
            out long dataStart,
            out long size)
        {
            dataStart = 0;
            size = 0;
            Span<byte> firstBuffer = stackalloc byte[1];
            if (source.Read(sizeOffset, firstBuffer) != 1 || firstBuffer[0] == 0)
            {
                return false;
            }

            var width = VintWidth(firstBuffer[0]);
            if (width is < 1 or > 8 || sizeOffset + width > limit)
            {
                return false;
            }

            var bytes = ReadBytes(sizeOffset, width);
            bytes[0] = firstBuffer[0];
            ulong encoded = (ulong)(firstBuffer[0] & (byte)(0xFF >> width));
            for (var index = 1; index < width; index++)
            {
                encoded = (encoded << 8) | bytes[index];
            }

            dataStart = sizeOffset + width;
            ulong mask = (1UL << (7 * width)) - 1;
            if (encoded == mask)
            {
                size = limit - dataStart;
            }
            else if (encoded <= long.MaxValue)
            {
                size = (long)encoded;
            }
            else
            {
                return false;
            }

            if (size < 0
                || size > 32 * 1024 * 1024
                    && !id.AsSpan().SequenceEqual(CuesId)
                    && !id.AsSpan().SequenceEqual(ClusterId)
                    && !id.AsSpan().SequenceEqual(SegmentId))
            {
                size = 0;
                return false;
            }

            return true;
        }

        private static int VintWidth(byte firstByte)
        {
            var value = firstByte;
            var width = 1;
            while (width <= 8 && (value & 0x80) == 0)
            {
                width++;
                value <<= 1;
            }

            return width;
        }
    }
}
