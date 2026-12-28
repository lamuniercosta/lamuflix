using System;
using System.Collections.Generic;
using System.Text;

namespace LamuFlix.UnitTests.Streaming;

internal sealed record Mp4EditSpec(ulong Duration, long MediaTime, short RateInteger = 1, ushort RateFraction = 0);

internal sealed class Mp4TrackSpec
{
    public string Handler { get; set; } = "vide";

    public uint Timescale { get; set; } = 1000;

    public ulong? MediaDuration { get; set; }

    public byte MediaVersion { get; set; }

    public List<(uint Count, uint Delta)> Deltas { get; set; } = [(8, 1000)];

    public uint? DeclaredDeltaEntries { get; set; }

    public List<(uint Count, long Offset)>? CompositionOffsets { get; set; }

    public byte CompositionVersion { get; set; }

    public List<uint>? SyncSamples { get; set; } = [1, 5];

    public uint? SampleCount { get; set; }

    public List<Mp4EditSpec>? Edits { get; set; }

    public byte EditVersion { get; set; }

    public bool RapGroup { get; set; }

    public bool RapDescription { get; set; }

    public int DecodingTimePaddingEntries { get; set; }

    public bool OmitSampleSizes { get; set; }

    public ulong SumDuration()
    {
        ulong total = 0;
        foreach (var (count, delta) in Deltas)
        {
            total += count * (ulong)delta;
        }

        return total;
    }

    public uint Count()
    {
        uint total = 0;
        foreach (var (count, _) in Deltas)
        {
            total += count;
        }

        return total;
    }
}

internal sealed class Mp4FileSpec
{
    public uint MovieTimescale { get; set; } = 1000;

    public byte MovieVersion { get; set; }

    public bool OmitMovieHeader { get; set; }

    public List<Mp4TrackSpec> Tracks { get; set; } = [new()];

    public bool MoovAtFront { get; set; }

    public int MdatBytes { get; set; } = 64;

    public bool LargeMdat { get; set; }

    public bool MdatToEndOfFile { get; set; }

    public bool FragmentedMovie { get; set; }

    public bool FragmentedMoof { get; set; }

    public bool DuplicateMoov { get; set; }

    public int MoovFreeBoxes { get; set; }
}

internal static class Mp4Fixture
{
    public static byte[] Create(Mp4FileSpec? spec = null)
    {
        spec ??= new Mp4FileSpec();
        var moov = Moov(spec);
        var moof = spec.FragmentedMoof ? Box("moof", []) : [];
        var head = Box("ftyp", [.. Encoding.ASCII.GetBytes("isom"), .. U32(512), .. Encoding.ASCII.GetBytes("isomiso2")]);
        var trailing = spec.DuplicateMoov ? moov : [];
        if (spec.MoovAtFront)
        {
            return [.. head, .. moov, .. moof, .. Mdat(spec)];
        }

        return [.. head, .. moof, .. Mdat(spec), .. moov, .. trailing];
    }

    private static byte[] RapGroupBox(bool description) =>
        Box(description ? "sgpd" : "sbgp", [.. U32(0), .. Encoding.ASCII.GetBytes("rap "), .. U32(0)]);

    private static byte[] Moov(Mp4FileSpec spec)
    {
        var children = new List<byte>();
        if (!spec.OmitMovieHeader)
        {
            children.AddRange(MovieHeader(spec));
        }

        foreach (var track in spec.Tracks)
        {
            children.AddRange(Track(track));
        }

        if (spec.FragmentedMovie)
        {
            children.AddRange(Box("mvex", []));
        }

        for (var index = 0; index < spec.MoovFreeBoxes; index++)
        {
            children.AddRange(Box("free", []));
        }

        return Box("moov", [.. children]);
    }

    private static byte[] MovieHeader(Mp4FileSpec spec)
    {
        var duration = 0UL;
        foreach (var track in spec.Tracks)
        {
            duration = Math.Max(duration, track.MediaDuration ?? track.SumDuration());
        }

        return HeaderBox("mvhd", spec.MovieVersion, spec.MovieTimescale, duration);
    }

    private static byte[] HeaderBox(string type, byte version, uint timescale, ulong duration)
    {
        var payload = new List<byte> { version, 0, 0, 0 };
        if (version == 1)
        {
            payload.AddRange(U64(0));
            payload.AddRange(U64(0));
            payload.AddRange(U32(timescale));
            payload.AddRange(U64(duration));
        }
        else
        {
            payload.AddRange(U32(0));
            payload.AddRange(U32(0));
            payload.AddRange(U32(timescale));
            payload.AddRange(U32((uint)duration));
        }

        return Box(type, [.. payload]);
    }

    private static byte[] Track(Mp4TrackSpec track)
    {
        var children = new List<byte>();
        if (track.Edits is { } edits)
        {
            children.AddRange(Box("edts", EditList(track, edits)));
        }

        children.AddRange(Media(track));
        return Box("trak", [.. children]);
    }

    private static byte[] Media(Mp4TrackSpec track)
    {
        var mdhd = HeaderBox("mdhd", track.MediaVersion, track.Timescale, track.MediaDuration ?? track.SumDuration());
        var hdlr = Box("hdlr", [.. U32(0), .. U32(0), .. Encoding.ASCII.GetBytes(track.Handler), .. new byte[12]]);
        var stbl = Box("stbl", SampleTable(track));
        return Box("mdia", [.. mdhd, .. hdlr, .. Box("minf", stbl)]);
    }

    private static byte[] SampleTable(Mp4TrackSpec track)
    {
        var boxes = new List<byte[]> { DecodingTimes(track) };
        AppendOptionalTableBoxes(track, boxes);
        var all = new List<byte>();
        foreach (var box in boxes)
        {
            all.AddRange(box);
        }

        return [.. all];
    }

    private static void AppendOptionalTableBoxes(Mp4TrackSpec track, List<byte[]> boxes)
    {
        if (track.CompositionOffsets is { } compositionOffsets)
        {
            boxes.Add(CompositionOffsets(track, compositionOffsets));
        }

        if (track.SyncSamples is { } syncSamples)
        {
            boxes.Add(SyncSamples(syncSamples));
        }

        if (!track.OmitSampleSizes)
        {
            boxes.Add(SampleSizes(track));
        }

        if (track.RapGroup)
        {
            boxes.Add(RapGroupBox(false));
        }

        if (track.RapDescription)
        {
            boxes.Add(RapGroupBox(true));
        }
    }

    private static byte[] DecodingTimes(Mp4TrackSpec track)
    {
        var declared = track.DeclaredDeltaEntries ?? (uint)(track.Deltas.Count + track.DecodingTimePaddingEntries);
        var payload = new List<byte>();
        payload.AddRange(U32(0));
        payload.AddRange(U32(declared));
        foreach (var (count, delta) in track.Deltas)
        {
            payload.AddRange(U32(count));
            payload.AddRange(U32(delta));
        }

        payload.AddRange(new byte[track.DecodingTimePaddingEntries * 8]);

        return Box("stts", [.. payload]);
    }

    private static byte[] CompositionOffsets(Mp4TrackSpec track, List<(uint Count, long Offset)> compositionOffsets)
    {
        var payload = new List<byte> { track.CompositionVersion, 0, 0, 0 };
        payload.AddRange(U32((uint)compositionOffsets.Count));
        foreach (var (count, offset) in compositionOffsets)
        {
            payload.AddRange(U32(count));
            payload.AddRange(track.CompositionVersion == 1 ? I32((int)offset) : U32((uint)offset));
        }

        return Box("ctts", [.. payload]);
    }

    private static byte[] SyncSamples(List<uint> syncSamples)
    {
        var payload = new List<byte>();
        payload.AddRange(U32(0));
        payload.AddRange(U32((uint)syncSamples.Count));
        foreach (var sample in syncSamples)
        {
            payload.AddRange(U32(sample));
        }

        return Box("stss", [.. payload]);
    }

    private static byte[] SampleSizes(Mp4TrackSpec track)
    {
        var count = track.SampleCount ?? track.Count();
        return Box("stsz", [.. U32(0), .. U32(0), .. U32(count)]);
    }

    private static byte[] EditList(Mp4TrackSpec track, List<Mp4EditSpec> edits)
    {
        var payload = new List<byte> { track.EditVersion, 0, 0, 0 };
        payload.AddRange(U32((uint)edits.Count));
        foreach (var edit in edits)
        {
            payload.AddRange(EditEntry(edit, track.EditVersion));
        }

        return Box("elst", [.. payload]);
    }

    private static byte[] EditEntry(Mp4EditSpec edit, byte version) =>
        version == 1
            ? [.. U64(edit.Duration), .. I64(edit.MediaTime), .. I16(edit.RateInteger), .. U16(edit.RateFraction)]
            : [.. U32((uint)edit.Duration), .. I32((int)edit.MediaTime), .. I16(edit.RateInteger), .. U16(edit.RateFraction)];

    private static byte[] Mdat(Mp4FileSpec spec)
    {
        var filler = new byte[spec.MdatBytes];
        if (spec.MdatToEndOfFile)
        {
            return [.. U32(0), .. Encoding.ASCII.GetBytes("mdat"), .. filler];
        }

        if (spec.LargeMdat)
        {
            return [.. U32(1), .. Encoding.ASCII.GetBytes("mdat"), .. U64((ulong)(16 + filler.Length)), .. filler];
        }

        return Box("mdat", filler);
    }

    private static byte[] Box(string type, byte[] payload) =>
        [.. U32((uint)(8 + payload.Length)), .. Encoding.ASCII.GetBytes(type), .. payload];

    private static byte[] U16(ushort value) => [(byte)(value >> 8), (byte)value];

    private static byte[] I16(short value) => U16(unchecked((ushort)value));

    private static byte[] U32(uint value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] I32(int value) => U32(unchecked((uint)value));

    private static byte[] U64(ulong value)
    {
        var bytes = new byte[8];
        for (var index = 7; index >= 0; index--)
        {
            bytes[index] = (byte)value;
            value >>= 8;
        }

        return bytes;
    }

    private static byte[] I64(long value) => U64(unchecked((ulong)value));
}
