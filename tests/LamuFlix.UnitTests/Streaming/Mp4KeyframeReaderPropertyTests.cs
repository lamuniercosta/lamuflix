// ReSharper disable NullableWarningSuppressionIsUsed
using System;
using System.Collections.Generic;
using FsCheck.Xunit;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class Mp4KeyframeReaderPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryRead_RandomValidTables_EqualsReferenceCalculation(int seed, int timescaleSeed)
    {
        var (spec, expectedKeys, durationMedia, timescale) = BuildRandomValid(seed, timescaleSeed);
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(Mp4Fixture.Create(spec)));
        if (result.Status != Mp4ReadStatus.Ok)
        {
            return false;
        }

        return Matches(result.Index!, expectedKeys, durationMedia, timescale);
    }

    private static (Mp4FileSpec Spec, List<long> ExpectedKeys, long DurationMedia, int Timescale) BuildRandomValid(int seed, int timescaleSeed)
    {
        var random = new Random(seed);
        var timescale = PickTimescale(timescaleSeed);
        var sampleCount = 1 + random.Next(40);
        var step = 100 + random.Next(4000);
        var presentations = new long[sampleCount];
        var increments = new long[sampleCount];
        var current = (long)random.Next(2000);
        for (var index = 0; index < sampleCount; index++)
        {
            increments[index] = index == 0 ? step : step + random.Next(3000);
            presentations[index] = current;
            current += increments[index];
        }

        var deltas = new List<(uint Count, uint Delta)>();
        var offsets = new List<(uint Count, long Offset)>();
        long dts = 0;
        for (var index = 0; index < sampleCount; index++)
        {
            deltas.Add((1, (uint)increments[index]));
            offsets.Add((1, presentations[index] - dts));
            dts += increments[index];
        }

        var sync = PickSyncSamples(random, sampleCount);

        var mediaTime = presentations[0];
        var segment = presentations[^1] + step - mediaTime;
        var track = new Mp4TrackSpec
        {
            Timescale = (uint)timescale,
            Deltas = deltas,
            CompositionVersion = 1,
            CompositionOffsets = offsets,
            SyncSamples = sync,
            Edits = [new Mp4EditSpec((ulong)segment, mediaTime)],
        };
        var spec = new Mp4FileSpec { MovieTimescale = (uint)timescale, Tracks = [track] };
        var expectedKeys = sync.ConvertAll(sample => presentations[sample - 1] - mediaTime);
        var durationMedia = Math.Min(segment, dts);
        return (spec, expectedKeys, durationMedia, timescale);
    }

    private static List<uint> PickSyncSamples(Random random, int sampleCount)
    {
        var sync = new List<uint>();
        for (var index = 0; index < sampleCount; index++)
        {
            if (index == 0 || random.Next(3) == 0)
            {
                sync.Add((uint)(index + 1));
            }
        }

        return sync;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryRead_RandomBytes_NeverThrowsAndOkResultIsWellFormed(byte[] bytes)
    {
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));
        return result.Status != Mp4ReadStatus.Ok || WellFormed(result.Index!);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryRead_TruncatedValidFile_NeverThrowsAndOkResultIsWellFormed(ushort cutSeed)
    {
        var valid = Mp4Fixture.Create();
        var cut = valid.Length == 0 ? 0 : cutSeed % (valid.Length + 1);
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(valid[..cut]));
        return result.Status != Mp4ReadStatus.Ok || WellFormed(result.Index!);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryRead_DamagedValidFile_NeverThrowsAndOkResultIsWellFormed(int seed, int positionSeed)
    {
        var bytes = Mp4Fixture.Create();
        var random = new Random(seed);
        var flips = 1 + random.Next(8);
        for (var flip = 0; flip < flips; flip++)
        {
            var position = Math.Abs(positionSeed + flip * 37) % bytes.Length;
            bytes[position] = (byte)random.Next(256);
        }

        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));
        return result.Status != Mp4ReadStatus.Ok || WellFormed(result.Index!);
    }

    [Fact]
    public void TryRead_HeaderOnlyHugeBoxes_ReadsOnlyHeaderBytes()
    {
        // arrange
        byte[] bytes =
        [
            0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0xFF, 0xFF, 0xFF, (byte)'m', (byte)'d', (byte)'a', (byte)'t',
        ];
        var counting = new CountingMp4Source(bytes);

        // act
        var result = Mp4KeyframeReader.TryRead(counting);

        // assert
        result.Status.ShouldNotBe(Mp4ReadStatus.Ok);
        counting.BytesRead.ShouldBeLessThan(4096);
    }

    private static bool Matches(KeyframeIndex index, List<long> keysMedia, long durationMedia, int timescale)
    {
        if (index.Keyframes.Count != keysMedia.Count)
        {
            return false;
        }

        for (var position = 0; position < keysMedia.Count; position++)
        {
            if (Math.Abs(index.Keyframes[position] - (keysMedia[position] * 1_000_000d / timescale / 1_000_000d)) > 0.000001)
            {
                return false;
            }
        }

        var expectedDuration = durationMedia * 1_000_000d / timescale / 1_000_000d;
        return Math.Abs(index.Duration - expectedDuration) <= 0.000001;
    }

    private static bool WellFormed(KeyframeIndex index)
    {
        if (index.Keyframes.Count == 0 || index.Duration <= 0 || index.Duration < index.Keyframes[^1])
        {
            return false;
        }

        return KeysInOrder(index);
    }

    private static bool KeysInOrder(KeyframeIndex index)
    {
        for (var position = 0; position < index.Keyframes.Count; position++)
        {
            if (index.Keyframes[position] < 0)
            {
                return false;
            }

            if (position > 0 && index.Keyframes[position] < index.Keyframes[position - 1])
            {
                return false;
            }
        }

        return true;
    }

    private static int PickTimescale(int seed)
    {
        var choices = new[] { 1000, 15360, 44100, 90000, 25, 30 };
        return choices[Math.Abs(seed) % choices.Length];
    }

    private sealed class CountingMp4Source(byte[] bytes) : IEbmlByteSource
    {
        public long Length => bytes.Length;

        public long BytesRead { get; private set; }

        public int Read(long offset, Span<byte> destination)
        {
            var available = (int)Math.Min(destination.Length, Math.Max(0, Length - offset));
            if (available <= 0)
            {
                return 0;
            }

            bytes.AsSpan((int)offset, available).CopyTo(destination);
            BytesRead += available;
            return available;
        }

        public void Dispose()
        {
        }
    }
}
