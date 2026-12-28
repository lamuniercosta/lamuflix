using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LamuFlix.Infrastructure.Streaming;

internal static class Mp4KeyframeReader
{
    private const long MaxTableBytes = 32L * 1024 * 1024;
    private const uint MaxSamples = 8_000_000;
    private const int MaxBoxes = 10_000;

    public static Mp4ReadResult TryRead(IEbmlByteSource source)
    {
        try
        {
            var cursor = new Cursor(source);
            return ReadIndex(cursor);
        }
        catch (Mp4FailException exception)
        {
            return Mp4ReadResult.Fail(exception.Status, exception.Message);
        }
        catch (OverflowException)
        {
            return Mp4ReadResult.Fail(Mp4ReadStatus.Unusable, "MP4 table overflow.");
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or IndexOutOfRangeException)
        {
            return Mp4ReadResult.Fail(Mp4ReadStatus.Invalid, "Malformed MP4 data.");
        }
    }

    private static Mp4ReadResult ReadIndex(Cursor cursor)
    {
        var moov = FindMoov(cursor);
        var facts = new MoovFacts();
        ParseMoov(cursor, moov, facts);
        return BuildIndex(facts);
    }

    private static Box FindMoov(Cursor cursor)
    {
        var position = 0L;
        var first = true;
        var boxCount = 0;
        Box? moov = null;
        while (position < cursor.Length)
        {
            if (++boxCount > MaxBoxes)
            {
                throw Fail("Too many top-level boxes.");
            }
            if (first)
            {
                RequireMp4FirstBox(cursor);
                first = false;
            }

            var box = ReadBox(cursor, position, cursor.Length);
            ApplyTopLevelBox(box, ref moov);
            position = box.End;
        }

        return moov ?? throw Fail("Missing moov box.");
    }

    private static void ApplyTopLevelBox(Box box, ref Box? moov)
    {
        if (box.Type == "moof")
        {
            throw Fail("Fragmented MP4 file.");
        }

        if (box.Type == "moov")
        {
            if (moov is not null)
            {
                throw Fail("Duplicate moov box.");
            }

            moov = box;
        }
    }

    private static void RequireMp4FirstBox(Cursor cursor)
    {
        if (cursor.Length < 8)
        {
            throw Fail("File too short for a box header.");
        }

        if (!IsMp4TopLevel(cursor.ReadType(4)))
        {
            throw new Mp4FailException(Mp4ReadStatus.NotMp4, "Not an MP4 file.");
        }
    }

    private static bool IsMp4TopLevel(string type) =>
        type is "ftyp" or "styp" or "free" or "skip" or "wide" or "pnot" or "mdat" or "moov" or "moof" or "uuid";

    private static void ParseMoov(Cursor cursor, Box moov, MoovFacts facts)
    {
        var position = moov.PayloadOffset;
        var boxCount = 0;
        while (position < moov.End)
        {
            if (++boxCount > MaxBoxes)
            {
                throw Fail("Too many moov boxes.");
            }

            var box = ReadBox(cursor, position, moov.End);
            ApplyMoovBox(cursor, box, facts);
            position = box.End;
        }
    }

    private static void ApplyMoovBox(Cursor cursor, Box box, MoovFacts facts)
    {
        if (box.Type == "mvhd")
        {
            facts.MovieTimescale = ParseTimescaleAndDuration(cursor, box).Timescale;
        }
        else if (box.Type == "trak")
        {
            facts.Tracks.Add(ParseTrack(cursor, box));
        }
        else if (box.Type == "mvex")
        {
            facts.Fragmented = true;
        }
    }

    private static (uint Timescale, ulong Duration) ParseTimescaleAndDuration(Cursor cursor, Box box)
    {
        var version = cursor.ReadByte(box.PayloadOffset);
        if (version == 1)
        {
            RequirePayload(box, 32);
            return (cursor.ReadU32(box.PayloadOffset + 20), cursor.ReadU64(box.PayloadOffset + 24));
        }

        if (version != 0)
        {
            throw Fail("Unsupported box version.");
        }

        RequirePayload(box, 20);
        return (cursor.ReadU32(box.PayloadOffset + 12), cursor.ReadU32(box.PayloadOffset + 16));
    }

    private static Mp4FailException Fail(string reason) => new(Mp4ReadStatus.Unusable, reason);

    private static TrackFacts ParseTrack(Cursor cursor, Box trak)
    {
        var facts = new TrackFacts();
        var position = trak.PayloadOffset;
        while (position < trak.End)
        {
            var box = ReadBox(cursor, position, trak.End);
            ApplyTrackBox(cursor, box, facts);
            position = box.End;
        }

        if (!facts.HasMedia)
        {
            throw Fail("Track without media box.");
        }

        return facts;
    }

    private static void ApplyTrackBox(Cursor cursor, Box box, TrackFacts facts)
    {
        if (box.Type == "mdia")
        {
            ParseMedia(cursor, box, facts);
            facts.HasMedia = true;
        }
        else if (box.Type == "edts")
        {
            ParseEdits(cursor, box, facts);
        }
    }

    private static void ParseMedia(Cursor cursor, Box media, TrackFacts facts)
    {
        var position = media.PayloadOffset;
        while (position < media.End)
        {
            var box = ReadBox(cursor, position, media.End);
            ApplyMediaBox(cursor, box, facts);
            position = box.End;
        }
    }

    private static void ApplyMediaBox(Cursor cursor, Box box, TrackFacts facts)
    {
        if (box.Type == "mdhd")
        {
            var parsed = ParseTimescaleAndDuration(cursor, box);
            facts.Timescale = parsed.Timescale;
            facts.HasMediaDuration = true;
        }
        else if (box.Type == "hdlr")
        {
            RequirePayload(box, 12);
            facts.Handler = cursor.ReadType(box.PayloadOffset + 8);
        }
        else if (box.Type == "minf")
        {
            ParseMediaInfo(cursor, box, facts);
        }
    }

    private static void ParseMediaInfo(Cursor cursor, Box mediaInfo, TrackFacts facts)
    {
        var position = mediaInfo.PayloadOffset;
        while (position < mediaInfo.End)
        {
            var box = ReadBox(cursor, position, mediaInfo.End);
            if (box.Type == "stbl")
            {
                ParseSampleTable(cursor, box, facts);
            }

            position = box.End;
        }
    }

    private static void ParseEdits(Cursor cursor, Box edits, TrackFacts facts)
    {
        var position = edits.PayloadOffset;
        while (position < edits.End)
        {
            var box = ReadBox(cursor, position, edits.End);
            if (box.Type == "elst")
            {
                facts.Edits = ParseEditList(cursor, box);
                facts.HasEdits = true;
            }

            position = box.End;
        }
    }

    private static void ParseSampleTable(Cursor cursor, Box table, TrackFacts facts)
    {
        var position = table.PayloadOffset;
        while (position < table.End)
        {
            var box = ReadBox(cursor, position, table.End);
            ApplySampleTableBox(cursor, box, facts);
            position = box.End;
        }
    }

    private static void ApplySampleTableBox(Cursor cursor, Box box, TrackFacts facts)
    {
        if (IsTableBox(box.Type))
        {
            ApplyTableBox(cursor, box, facts);
        }
        else if (box.Type is "stsz" or "sbgp" or "sgpd")
        {
            ApplyOtherTableBox(cursor, box, facts);
        }
    }

    private static bool IsTableBox(string type) => type is "stts" or "ctts" or "stss";

    private static void ApplyTableBox(Cursor cursor, Box box, TrackFacts facts)
    {
        switch (box.Type)
        {
            case "stts":
                ParseDecodingTimes(cursor, box, facts);
                break;
            case "ctts":
                ParseCompositionOffsets(cursor, box, facts);
                break;
            default:
                ParseSyncSamples(cursor, box, facts);
                break;
        }
    }

    private static void ApplyOtherTableBox(Cursor cursor, Box box, TrackFacts facts)
    {
        if (box.Type == "stsz")
        {
            RequirePayload(box, 12);
            facts.SampleCount = cursor.ReadU32(box.PayloadOffset + 8);
            facts.HasSampleCount = true;
        }
        else
        {
            ApplySampleGroup(cursor, box, facts);
        }
    }

    private static void ApplySampleGroup(Cursor cursor, Box box, TrackFacts facts)
    {
        RequirePayload(box, 8);
        if (cursor.ReadType(box.PayloadOffset + 4) == "rap ")
        {
            facts.HasRapGroup = true;
        }
    }

    private static void ParseDecodingTimes(Cursor cursor, Box box, TrackFacts facts)
    {
        RequireTable(box);
        facts.SampleDeltas = [];
        foreach (var (count, delta) in ReadEntries(cursor, box))
        {
            if (count > 0)
            {
                facts.SampleDeltas.Add((count, delta));
            }
        }

        facts.HasSampleDeltas = true;
    }

    private static void ParseCompositionOffsets(Cursor cursor, Box box, TrackFacts facts)
    {
        RequireTable(box);
        var version = cursor.ReadByte(box.PayloadOffset);
        if (version > 1)
        {
            throw Fail("Unsupported composition offset version.");
        }

        facts.CompositionSigned = version == 1;
        facts.CompositionOffsets = [];
        foreach (var (count, raw) in ReadEntries(cursor, box))
        {
            if (count > 0)
            {
                facts.CompositionOffsets.Add((count, facts.CompositionSigned ? unchecked((int)raw) : raw));
            }
        }

        facts.HasCompositionOffsets = true;
    }

    private static void ParseSyncSamples(Cursor cursor, Box box, TrackFacts facts)
    {
        RequireTable(box);
        facts.SyncSamples = ReadU32Entries(cursor, box);
        facts.HasSyncSamples = true;
    }

    private static List<(uint Count, uint Value)> ReadEntries(Cursor cursor, Box box)
    {
        RequirePayload(box, 8);
        var count = cursor.ReadU32(box.PayloadOffset + 4);
        RequireEntryBytes(box, count, 8);
        var entries = new List<(uint Count, uint Value)>((int)count);
        for (var index = 0; index < count; index++)
        {
            var offset = box.PayloadOffset + 8 + (index * 8L);
            entries.Add((cursor.ReadU32(offset), cursor.ReadU32(offset + 4)));
        }

        return entries;
    }

    private static List<uint> ReadU32Entries(Cursor cursor, Box box)
    {
        RequirePayload(box, 8);
        var count = cursor.ReadU32(box.PayloadOffset + 4);
        RequireEntryBytes(box, count, 4);
        var entries = new List<uint>((int)count);
        for (var index = 0; index < count; index++)
        {
            entries.Add(cursor.ReadU32(box.PayloadOffset + 8 + (index * 4L)));
        }

        return entries;
    }

    private static void RequireEntryBytes(Box box, uint count, int entrySize)
    {
        var needed = 8UL + (count * (ulong)entrySize);
        if (needed > (ulong)box.PayloadSize)
        {
            throw Fail("Table entries overrun their box.");
        }
    }

    private static List<EditEntry> ParseEditList(Cursor cursor, Box box)
    {
        RequireTable(box);
        RequirePayload(box, 8);
        var version = cursor.ReadByte(box.PayloadOffset);
        if (version > 1)
        {
            throw Fail("Unsupported edit list version.");
        }

        var count = cursor.ReadU32(box.PayloadOffset + 4);
        var entrySize = version == 1 ? 20 : 12;
        RequireEntryBytes(box, count, entrySize);
        var entries = new List<EditEntry>((int)count);
        for (var index = 0; index < count; index++)
        {
            entries.Add(ReadEditEntry(cursor, box, index, entrySize, version));
        }

        return entries;
    }

    private static EditEntry ReadEditEntry(Cursor cursor, Box box, int index, int entrySize, byte version)
    {
        var offset = box.PayloadOffset + 8 + (index * (long)entrySize);
        return version == 1
            ? new EditEntry(cursor.ReadU64(offset), cursor.ReadI64(offset + 8), cursor.ReadI16(offset + 16), cursor.ReadU16(offset + 18))
            : new EditEntry(cursor.ReadU32(offset), cursor.ReadI32(offset + 4), cursor.ReadI16(offset + 8), cursor.ReadU16(offset + 10));
    }

    private static Mp4ReadResult BuildIndex(MoovFacts facts)
    {
        if (facts.Fragmented)
        {
            throw Fail("Fragmented MP4 file.");
        }

        if (facts.MovieTimescale == 0 || facts.Tracks.Count == 0)
        {
            throw Fail("Missing movie header or tracks.");
        }

        var video = FirstVideoTrack(facts);
        var keyframes = ReadKeyframes(facts, video);
        var duration = ReadDuration(facts);
        if (duration == 0 || keyframes[^1] > duration)
        {
            throw Fail("Keyframe beyond duration.");
        }

        var index = new KeyframeIndex(
            keyframes.ConvertAll(value => value / 1_000_000d),
            duration / 1_000_000d);
        return new Mp4ReadResult(Mp4ReadStatus.Ok, index, string.Empty);
    }

    private static TrackFacts FirstVideoTrack(MoovFacts facts)
    {
        foreach (var track in facts.Tracks)
        {
            if (track.Handler == "vide")
            {
                return track;
            }
        }

        throw Fail("No video track.");
    }

    private static long ReadDuration(MoovFacts facts)
    {
        var duration = 0L;
        var otherDuration = 0L;
        foreach (var track in facts.Tracks)
        {
            var end = TrackEndMicroseconds(facts.MovieTimescale, track);
            if (track.Handler is "vide" or "soun")
            {
                duration = Math.Max(duration, end);
            }
            else
            {
                otherDuration = Math.Max(otherDuration, end);
            }
        }

        if (otherDuration > duration)
        {
            throw Fail("Non audio/video track ends after the film.");
        }

        return duration;
    }

    private static long TrackEndMicroseconds(uint movieTimescale, TrackFacts track)
    {
        ValidateTrackBasics(track);
        var edit = ReadEditInfo(movieTimescale, track);
        var total = SampleDuration(track);
        var segment = edit.HasEdit ? Math.Min(edit.SegmentMedia, total) : total;
        return RescaleMicroseconds(checked(edit.OffsetMedia + segment), track.Timescale);
    }

    private static long SampleDuration(TrackFacts track)
    {
        var total = SampleDurationAsUlong(track);
        if (total > long.MaxValue)
        {
            throw Fail("Track duration overflow.");
        }

        return (long)total;
    }

    private static List<long> ReadKeyframes(MoovFacts facts, TrackFacts video)
    {
        ValidateVideoTrack(video);
        var edit = ReadEditInfo(facts.MovieTimescale, video);
        var cursor = new SampleCursor(video);
        var keyframes = new List<long>();
        var syncIndex = 0;
        while (cursor.Sample < video.SampleCount && syncIndex < video.SyncSamples.Count)
        {
            ApplySample(video, edit, cursor, keyframes, ref syncIndex);
            cursor.Advance();
        }

        if (keyframes.Count == 0)
        {
            throw Fail("No keyframe inside the edit.");
        }

        return keyframes;
    }

    private static void ApplySample(
        TrackFacts video, EditInfo edit, SampleCursor cursor, List<long> keyframes, ref int syncIndex)
    {
        if (video.SyncSamples[syncIndex] != cursor.Sample + 1)
        {
            return;
        }

        var presentation = PresentationMicroseconds(video, edit, cursor.CompositionTime);
        syncIndex++;
        if (presentation is null)
        {
            return;
        }

        if (keyframes.Count > 0 && presentation.Value < keyframes[^1])
        {
            throw Fail("Keyframes are not sorted.");
        }

        keyframes.Add(presentation.Value);
    }

    private static long? PresentationMicroseconds(TrackFacts video, EditInfo edit, long compositionTime)
    {
        if (!edit.HasEdit)
        {
            return RescaleMicroseconds(RequirePresentation(compositionTime), video.Timescale);
        }

        var relative = (Int128)compositionTime - edit.MediaTime;
        if (relative < 0 || relative >= edit.SegmentMedia)
        {
            return null;
        }

        return RescaleMicroseconds(checked(edit.OffsetMedia + (long)relative), video.Timescale);
    }

    private static long RequirePresentation(long compositionTime)
    {
        if (compositionTime < 0)
        {
            throw Fail("Negative keyframe time.");
        }

        return compositionTime;
    }

    private static void ValidateVideoTrack(TrackFacts video)
    {
        ValidateTrackBasics(video);
        if (!video.HasSyncSamples || video.SyncSamples.Count == 0 || video.HasRapGroup)
        {
            throw Fail("No usable sync sample table.");
        }

        if (video.SampleCount > MaxSamples)
        {
            throw Fail("Sample count over limit.");
        }

        ValidateSyncSamples(video);
        if (video.HasCompositionOffsets)
        {
            ValidateCompositionCount(video);
        }
    }

    private static void ValidateTrackBasics(TrackFacts track)
    {
        if (track.Timescale == 0 || !track.HasMediaDuration || !track.HasSampleDeltas || !track.HasSampleCount)
        {
            throw Fail("Track tables are missing.");
        }

        if (CountSamples(track) != track.SampleCount)
        {
            throw Fail("Sample counts disagree.");
        }
    }

    private static ulong CountSamples(TrackFacts track)
    {
        var total = 0UL;
        foreach (var entry in track.SampleDeltas)
        {
            total = checked(total + entry.Count);
        }

        return total;
    }

    private static ulong SampleDurationAsUlong(TrackFacts track)
    {
        var total = 0UL;
        foreach (var entry in track.SampleDeltas)
        {
            total = checked(total + ((ulong)entry.Count * entry.Delta));
        }

        return total;
    }

    private static void ValidateSyncSamples(TrackFacts video)
    {
        var previous = 0u;
        foreach (var sample in video.SyncSamples)
        {
            if (sample <= previous || sample > video.SampleCount)
            {
                throw Fail("Sync samples are invalid.");
            }

            previous = sample;
        }
    }

    private static void ValidateCompositionCount(TrackFacts video)
    {
        var total = 0UL;
        foreach (var entry in video.CompositionOffsets)
        {
            total = checked(total + entry.Count);
        }

        if (total != video.SampleCount)
        {
            throw Fail("Composition counts disagree.");
        }
    }

    private static EditInfo ReadEditInfo(uint movieTimescale, TrackFacts track)
    {
        if (!track.HasEdits)
        {
            return new EditInfo(false, 0, 0, 0);
        }

        var leading = 0UL;
        long mediaTime = 0;
        ulong segment = 0;
        var seen = false;
        foreach (var entry in track.Edits)
        {
            ApplyEditEntry(entry, ref leading, ref mediaTime, ref segment, ref seen);
        }

        if (!seen)
        {
            throw Fail("Edit list has no media segment.");
        }

        return new EditInfo(
            true,
            ConvertTimescale(leading, movieTimescale, track.Timescale),
            mediaTime,
            ConvertTimescale(segment, movieTimescale, track.Timescale));
    }

    private static void ApplyEditEntry(
        EditEntry entry, ref ulong leading, ref long mediaTime, ref ulong segment, ref bool seen)
    {
        if (entry.RateInteger != 1 || entry.RateFraction != 0)
        {
            throw Fail("Edit rate is not one.");
        }

        if (entry.MediaTime < 0)
        {
            if (seen)
            {
                throw Fail("Empty edit after media segment.");
            }

            ApplyEmptyEdit(entry, ref leading);
            return;
        }

        if (seen)
        {
            throw Fail("Multiple edit segments.");
        }

        seen = true;
        mediaTime = entry.MediaTime;
        segment = entry.Duration;
    }

    private static void ApplyEmptyEdit(EditEntry entry, ref ulong leading)
    {
        leading = checked(leading + entry.Duration);
    }

    private static long ConvertTimescale(ulong value, uint fromTimescale, uint toTimescale)
    {
        var converted = ((Int128)value * toTimescale + (fromTimescale / 2)) / fromTimescale;
        if (converted > long.MaxValue)
        {
            throw Fail("Converted time overflow.");
        }

        return (long)converted;
    }

    private static long RescaleMicroseconds(long value, uint timescale)
    {
        var scaled = ((Int128)value * 1_000_000) + (timescale / 2);
        var microseconds = scaled / timescale;
        if (microseconds > long.MaxValue || microseconds < 0)
        {
            throw Fail("Time overflow.");
        }

        return (long)microseconds;
    }

    private static Box ReadBox(Cursor cursor, long offset, long limit)
    {
        if (offset < 0 || limit - offset < 8 || limit > cursor.Length)
        {
            throw Fail("Box header overruns its parent.");
        }

        var size = ResolveBoxSize(cursor, offset, limit, out var headerSize);
        return MakeBox(cursor, offset, limit, headerSize, size);
    }

    private static long ResolveBoxSize(Cursor cursor, long offset, long limit, out long headerSize)
    {
        var size32 = cursor.ReadU32(offset);
        headerSize = 8L;
        if (size32 == 1)
        {
            if (limit - offset < 16)
            {
                throw Fail("Large box header overruns its parent.");
            }

            headerSize = 16;
            return ReadLargeBoxSize(cursor, offset);
        }

        return size32 == 0 ? limit - offset : size32;
    }

    private static long ReadLargeBoxSize(Cursor cursor, long offset)
    {
        var size = cursor.ReadU64(offset + 8);
        if (size > long.MaxValue)
        {
            throw Fail("Large box size overflow.");
        }

        return (long)size;
    }

    private static Box MakeBox(Cursor cursor, long offset, long limit, long headerSize, long size)
    {
        var type = cursor.ReadType(offset + 4);
        if (size < headerSize || size > limit - offset)
        {
            throw Fail("Box overruns its parent.");
        }

        return new Box(type, offset + headerSize, offset + size, size - headerSize);
    }

    private static void RequirePayload(Box box, long minimum)
    {
        if (box.PayloadSize < minimum)
        {
            throw Fail("Box payload is too small.");
        }
    }

    private static void RequireTable(Box box)
    {
        if (box.PayloadSize > MaxTableBytes)
        {
            throw Fail("Table over size limit.");
        }
    }

    private readonly record struct Box(string Type, long PayloadOffset, long End, long PayloadSize);

    private readonly record struct EditEntry(ulong Duration, long MediaTime, short RateInteger, ushort RateFraction);

    private readonly record struct EditInfo(bool HasEdit, long OffsetMedia, long MediaTime, long SegmentMedia);

    private sealed class MoovFacts
    {
        public uint MovieTimescale { get; set; }

        public bool Fragmented { get; set; }

        public List<TrackFacts> Tracks { get; } = [];
    }

    private sealed class TrackFacts
    {
        public string Handler { get; set; } = string.Empty;

        public uint Timescale { get; set; }

        public bool HasMedia { get; set; }

        public bool HasMediaDuration { get; set; }

        public List<(uint Count, uint Delta)> SampleDeltas { get; set; } = [];

        public bool HasSampleDeltas { get; set; }

        public List<(uint Count, long Offset)> CompositionOffsets { get; set; } = [];

        public bool HasCompositionOffsets { get; set; }

        public bool CompositionSigned { get; set; }

        public List<uint> SyncSamples { get; set; } = [];

        public bool HasSyncSamples { get; set; }

        public uint SampleCount { get; set; }

        public bool HasSampleCount { get; set; }

        public List<EditEntry> Edits { get; set; } = [];

        public bool HasEdits { get; set; }

        public bool HasRapGroup { get; set; }
    }

    private sealed class Mp4FailException(Mp4ReadStatus status, string message) : Exception(message)
    {
        public Mp4ReadStatus Status { get; } = status;
    }

    private sealed class SampleCursor
    {
        private readonly TrackFacts track;
        private uint deltaRemaining;
        private uint offsetRemaining;
        private int deltaIndex;
        private int offsetIndex;

        public SampleCursor(TrackFacts track)
        {
            this.track = track;
            deltaRemaining = track.SampleDeltas[0].Count;
            if (track.HasCompositionOffsets)
            {
                offsetRemaining = track.CompositionOffsets[0].Count;
                Offset = track.CompositionOffsets[0].Offset;
            }
        }

        public long Sample { get; private set; }

        private long Offset { get; set; }

        public long CompositionTime => checked(SampleDts + Offset);

        private long SampleDts { get; set; }

        public void Advance()
        {
            SampleDts = checked(SampleDts + track.SampleDeltas[deltaIndex].Delta);
            Sample++;
            AdvanceDelta();
            AdvanceOffset();
        }

        private void AdvanceDelta()
        {
            deltaRemaining--;
            if (deltaRemaining == 0 && Sample < track.SampleCount)
            {
                deltaIndex++;
                deltaRemaining = track.SampleDeltas[deltaIndex].Count;
            }
        }

        private void AdvanceOffset()
        {
            if (!track.HasCompositionOffsets)
            {
                return;
            }

            offsetRemaining--;
            if (offsetRemaining == 0 && Sample < track.SampleCount)
            {
                offsetIndex++;
                offsetRemaining = track.CompositionOffsets[offsetIndex].Count;
            }

            Offset = track.CompositionOffsets[offsetIndex].Offset;
        }
    }

    private sealed class Cursor(IEbmlByteSource source)
    {
        public long Length => source.Length;

        public byte ReadByte(long offset) => ReadBytes(offset, 1)[0];

        private byte[] ReadBytes(long offset, int count)
        {
            var bytes = new byte[count];
            var read = source.Read(offset, bytes);
            if (read != count)
            {
                throw new IOException($"Truncated MP4 box at {offset} count {count} length {Length}.");
            }

            return bytes;
        }

        public uint ReadU32(long offset) => BinaryPrimitives.ReadUInt32BigEndian(ReadBytes(offset, 4));

        public ulong ReadU64(long offset) => BinaryPrimitives.ReadUInt64BigEndian(ReadBytes(offset, 8));

        public int ReadI32(long offset) => BinaryPrimitives.ReadInt32BigEndian(ReadBytes(offset, 4));

        public long ReadI64(long offset) => BinaryPrimitives.ReadInt64BigEndian(ReadBytes(offset, 8));

        public short ReadI16(long offset) => BinaryPrimitives.ReadInt16BigEndian(ReadBytes(offset, 2));

        public ushort ReadU16(long offset) => BinaryPrimitives.ReadUInt16BigEndian(ReadBytes(offset, 2));

        public string ReadType(long offset) => Encoding.ASCII.GetString(ReadBytes(offset, 4));
    }
}

