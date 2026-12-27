using System;
using System.Collections.Generic;
using System.IO;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class EbmlBufferedSourceTests
{
    [Fact]
    public void Read_OneByteSequentialReadsOver400KiB_UsesAtMostTenInnerReads()
    {
        // arrange
        var data = SeededBytes(400 * 1024, 1);
        var inner = new CountingEbmlSource(data);
        using var source = new EbmlBufferedSource(inner);
        var actual = new byte[data.Length];

        // act
        var readCount = 0;
        for (var offset = 0; offset < data.Length; offset++)
        {
            readCount += source.Read(offset, actual.AsSpan(offset, 1));
        }

        // assert
        readCount.ShouldBe(data.Length);
        actual.AsSpan().SequenceEqual(data).ShouldBeTrue();
        inner.Reads.Count.ShouldBeLessThanOrEqualTo(10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(12345)]
    public void Read_SeededRandomAccess_MatchesMemorySource(int seed)
    {
        // arrange
        const int Length = 400 * 1024;
        var data = SeededBytes(Length, seed);
        var inner = new CountingEbmlSource(data);
        using var source = new EbmlBufferedSource(inner);
        using var memory = new EbmlMemorySource(data);
        var random = new Random(seed);

        // act
        for (var iteration = 0; iteration < 1000; iteration++)
        {
            var offset = NextOffset(random, Length);
            var size = random.Next(300 * 1024 + 1);
            var actual = new byte[size];
            var expected = new byte[size];
            var actualRead = source.Read(offset, actual);
            var expectedRead = memory.Read(offset, expected);

            // assert
            actualRead.ShouldBe(expectedRead);
            actual.AsSpan().SequenceEqual(expected).ShouldBeTrue();
        }
    }

    [Fact]
    public void Read_InnerReturnsShortReads_StillReturnsFullData()
    {
        // arrange
        var data = SeededBytes(8192, 9);
        var inner = new CountingEbmlSource(data) { MaxPerRead = 7 };
        using var source = new EbmlBufferedSource(inner);
        var actual = new byte[data.Length];

        // act
        var read = source.Read(0, actual);

        // assert
        read.ShouldBe(data.Length);
        actual.AsSpan().SequenceEqual(data).ShouldBeTrue();
        inner.Reads.Count.ShouldBeGreaterThan(100);
    }

    [Fact]
    public void Read_FarApartJumps_ReadsOnlyMinimumBlockPerJump()
    {
        // arrange
        var data = SeededBytes(1024 * 1024, 4);
        var inner = new CountingEbmlSource(data);
        using var source = new EbmlBufferedSource(inner);
        var offsets = new[] { 0, 200_000, 400_000, 600_000, 800_000 };
        var actual = new byte[4];

        // act
        foreach (var offset in offsets)
        {
            source.Read(offset, actual).ShouldBe(4);
        }

        // assert
        inner.Reads.Count.ShouldBe(offsets.Length);
        foreach (var read in inner.Reads)
        {
            read.Length.ShouldBeLessThanOrEqualTo(4096);
        }

        actual.AsSpan().SequenceEqual(data.AsSpan(800_000, 4)).ShouldBeTrue();
    }

    [Fact]
    public void Read_InnerThrowsOnce_NextReadAtSameOffsetReturnsData()
    {
        // arrange
        var data = SeededBytes(100, 5);
        var inner = new CountingEbmlSource(data) { ThrowNextRead = true };
        using var source = new EbmlBufferedSource(inner);
        var actual = new byte[1];

        // act
        Should.Throw<IOException>(() => source.Read(0, actual));
        var read = source.Read(0, actual);

        // assert
        read.ShouldBe(1);
        actual[0].ShouldBe(data[0]);
    }

    [Fact]
    public void Read_SequentialGrowthThenFarJump_RequestsAtMostMinimumBlock()
    {
        // arrange
        var data = SeededBytes(1024 * 1024, 11);
        var inner = new CountingEbmlSource(data);
        using var source = new EbmlBufferedSource(inner);
        var actual = new byte[1];
        var offset = 0;
        while (inner.Reads.Count == 0 || inner.Reads[^1].Length <= 4096)
        {
            source.Read(offset, actual).ShouldBe(1);
            offset++;
        }

        const long JumpOffset = 400_000;

        // act
        var read = source.Read(JumpOffset, actual);

        // assert
        read.ShouldBe(1);
        actual[0].ShouldBe(data[JumpOffset]);
        inner.Reads[^1].Offset.ShouldBe(JumpOffset);
        inner.Reads[^1].Length.ShouldBeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void Read_FarJumpRefillThrows_RetryAndFirstOffsetReturnCurrentBytes()
    {
        // arrange
        var data = SeededBytes(100_000, 12);
        var inner = new CountingEbmlSource(data);
        using var source = new EbmlBufferedSource(inner);
        var first = new byte[16];
        source.Read(0, first).ShouldBe(first.Length);
        first.AsSpan().SequenceEqual(data.AsSpan(0, first.Length)).ShouldBeTrue();
        var originalFirstByte = data[0];
        var updatedFirstByte = (byte)(originalFirstByte ^ 0xFF);
        inner.SetByte(0, updatedFirstByte);
        var jumpOffset = data.Length - 200;
        var actual = new byte[1];
        inner.ThrowNextRead = true;

        // act
        Should.Throw<IOException>(() => source.Read(jumpOffset, actual));
        var returnedToFirst = source.Read(0, actual);
        var firstByteAfterFailure = actual[0];
        var retried = source.Read(jumpOffset, actual);
        var retriedByte = actual[0];
        var returnedAgain = source.Read(0, actual);

        // assert
        updatedFirstByte.ShouldNotBe(originalFirstByte);
        returnedToFirst.ShouldBe(1);
        firstByteAfterFailure.ShouldBe(updatedFirstByte);
        retried.ShouldBe(1);
        retriedByte.ShouldBe(data[jumpOffset]);
        returnedAgain.ShouldBe(1);
        actual[0].ShouldBe(updatedFirstByte);
    }

    [Fact]
    public void Read_DeclaredLengthLongerThanData_ReturnsOnlyRealBytes()
    {
        // arrange
        var data = SeededBytes(5000, 6);
        var inner = new CountingEbmlSource(data) { DeclaredLength = 20_000 };
        using var source = new EbmlBufferedSource(inner);
        var actual = new byte[20_000];

        // act
        var read = source.Read(0, actual);
        var beyond = source.Read(data.Length, actual.AsSpan(0, 1));

        // assert
        source.Length.ShouldBe(20_000);
        read.ShouldBe(data.Length);
        actual.AsSpan(0, data.Length).SequenceEqual(data).ShouldBeTrue();
        beyond.ShouldBe(0);
    }

    private static byte[] SeededBytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static int NextOffset(Random random, int length)
    {
        var roll = random.Next(10);
        if (roll == 0)
        {
            return length + random.Next(1, 64);
        }

        if (roll == 1)
        {
            return Math.Max(0, length - random.Next(1, 64));
        }

        return random.Next(length + 1);
    }
}

internal sealed class CountingEbmlSource(byte[] bytes) : IEbmlByteSource
{
    private readonly List<(long Offset, int Length)> reads = [];

    public long Length => DeclaredLength ?? bytes.Length;

    public long? DeclaredLength { get; set; }

    public int MaxPerRead { get; set; } = int.MaxValue;

    public bool ThrowNextRead { get; set; }

    public IReadOnlyList<(long Offset, int Length)> Reads => reads;

    public void SetByte(long offset, byte value)
    {
        bytes[offset] = value;
    }

    public int Read(long offset, Span<byte> destination)
    {
        reads.Add((offset, destination.Length));
        if (ThrowNextRead)
        {
            ThrowNextRead = false;
            throw new IOException("scripted read failure");
        }

        var remaining = Math.Max(0L, bytes.Length - offset);
        var available = (int)Math.Min(Math.Min(destination.Length, MaxPerRead), remaining);
        if (available <= 0)
        {
            return 0;
        }

        bytes.AsSpan((int)offset, available).CopyTo(destination);
        return available;
    }

    public void Dispose()
    {
    }
}
