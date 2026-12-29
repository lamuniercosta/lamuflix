using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Infrastructure.Adapters;

namespace LamuFlix.UnitTests;

public sealed class ZipSubtitleArchiveReaderTests
{
    private const string ReleaseName = "Alpha.Beta.2024";
    private static readonly ZipSubtitleArchiveLimits StandardLimits = new(1_048_576, 4_194_304, 32);

    [Fact]
    public async Task Read_ZipWithOneSafeSrt_ReturnsTheSrtBytes()
    {
        // arrange
        var payload = Srt("first cue");
        using var source = Archive(new ArchiveEntry("subtitle.srt", payload));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.IsSuccess.ShouldBeTrue();
        result.FailureReason.ShouldBeNull();
        Encoding.UTF8.GetString(Payload(result)).ShouldBe(payload);
    }

    [Fact]
    public async Task Read_CompressedBytesAboveCallerCap_ReturnsCompressedLimitExceeded()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("subtitle.srt", Srt("first cue")));
        var limits = new ZipSubtitleArchiveLimits(source.Length - 1, 4_194_304, 32);

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, limits, ReleaseName, CancellationToken.None);

        // assert
        result.IsSuccess.ShouldBeFalse();
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.CompressedLimitExceeded);
    }

    [Fact]
    public async Task Read_ActualCompressedBytesAboveCapWithoutLengthHeader_StopsAtTheBound()
    {
        // arrange
        var payload = Archive(new ArchiveEntry("subtitle.srt", Srt(new string('x', 8_192))));
        await using var source = new UnreliableLengthStream(payload.ToArray());
        var limits = new ZipSubtitleArchiveLimits(64, 4_194_304, 32);

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, limits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.CompressedLimitExceeded);
        source.BytesRead.ShouldBeLessThanOrEqualTo(65);
    }

    [Fact]
    public async Task Read_ZipBombExpandedBytesAboveCallerCap_ReturnsExpandedLimitExceeded()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("subtitle.srt", Srt(new string('A', 65_536))));
        var limits = new ZipSubtitleArchiveLimits(1_048_576, 128, 32);

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, limits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.ExpandedLimitExceeded);
    }

    [Fact]
    public async Task Read_TooManyEntries_ReturnsEntryLimitExceeded()
    {
        // arrange
        using var source = Archive(
            new ArchiveEntry("one.srt", Srt("first")),
            new ArchiveEntry("readme.txt", "notes"),
            new ArchiveEntry("two.srt", Srt("second")));
        var limits = new ZipSubtitleArchiveLimits(1_048_576, 4_194_304, 2);

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, limits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.EntryLimitExceeded);
    }

    [Theory]
    [InlineData("../x.srt")]
    [InlineData("..\\x.srt")]
    [InlineData("folder/../x.srt")]
    [InlineData("folder\\..\\x.srt")]
    [InlineData("/x.srt")]
    [InlineData("\\x.srt")]
    [InlineData("C:\\x.srt")]
    [InlineData("C:/x.srt")]
    [InlineData("\\\\server\\share\\x.srt")]
    public async Task Read_UnsafeEntryName_ReturnsUnsafeEntryName(string name)
    {
        // arrange
        using var source = Archive(new ArchiveEntry(name, Srt("first cue")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.UnsafeEntryName);
    }

    [Fact]
    public async Task Read_UnsafeNameWithUntrustedMarker_ReasonOmitsTheMarkerText()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("UNTRUSTED_MARKER/../secret.srt", Srt("first cue")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        var reason = result.FailureReason
            ?? throw new InvalidOperationException("Expected a failure reason.");
        reason.ToString().ShouldNotContain("UNTRUSTED_MARKER");
    }

    [Fact]
    public async Task Read_ArchiveWithoutSrt_ReturnsNoSubtitleEntry()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("notes.txt", "no subtitle here"));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.NoSubtitleEntry);
    }

    [Fact]
    public async Task Read_MalformedZip_ReturnsInvalidArchive()
    {
        // arrange
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("this is not a zip archive"));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.InvalidArchive);
    }

    [Fact]
    public async Task Read_MultipleSrtEntries_SelectsExactNormalizedStemBeforeOtherRanks()
    {
        // arrange
        using var source = Archive(
            new ArchiveEntry("other.srt", Srt("larger other", 40)),
            new ArchiveEntry("alpha beta 2024.srt", Srt("exact")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        Encoding.UTF8.GetString(Payload(result)).ShouldContain("exact");
    }

    [Fact]
    public async Task Read_MultipleSrtEntries_SelectsSharedTokensBeforeLargerSize()
    {
        // arrange
        using var source = Archive(
            new ArchiveEntry("unrelated.srt", Srt("larger", 80)),
            new ArchiveEntry("alpha.beta.other.srt", Srt("shared")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        Encoding.UTF8.GetString(Payload(result)).ShouldContain("shared");
    }

    [Fact]
    public async Task Read_MultipleSrtEntries_SelectsLargestActualPayloadOnEqualNameRanks()
    {
        // arrange
        using var source = Archive(
            new ArchiveEntry("a.srt", Srt("small")),
            new ArchiveEntry("b.srt", Srt("large", 60)));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        Encoding.UTF8.GetString(Payload(result)).ShouldContain("large");
    }

    [Fact]
    public async Task Read_MultipleSrtEntries_SelectsOrdinalFirstNameOnEqualSize()
    {
        // arrange
        using var source = Archive(
            new ArchiveEntry("z.srt", Srt("zzzz")),
            new ArchiveEntry("a.srt", Srt("aaaa")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.IsSuccess.ShouldBeTrue();
        var content = Encoding.UTF8.GetString(Payload(result));
        content.ShouldContain("aaaa");
        content.ShouldNotContain("zzzz");
    }

    [Fact]
    public async Task Read_SelectedSrtBytes_PassTheExistingHandlerDecoderAndConverter()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("subtitle.srt", Srt("handler seam")));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(
            source,
            StandardLimits,
            ReleaseName,
            CancellationToken.None);

        // assert
        result.IsSuccess.ShouldBeTrue();
        var converted = SubtitleWebVttConverter.Convert(
            SubtitleTextDecoder.Decode(Payload(result)),
            new SubtitleConversionLimits(100, 200, 10_000));
        converted.ShouldContain("handler seam");
    }

    [Fact]
    public async Task Read_SelectedPayloadFailingExistingSrtValidation_ReturnsInvalidSubtitlePayload()
    {
        // arrange
        using var source = Archive(new ArchiveEntry("subtitle.srt", "plain text without cues"));

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, CancellationToken.None);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.InvalidSubtitlePayload);
    }

    [Fact]
    public async Task Read_CancelledBeforeCompressedRead_ThrowsAndDisposesOwnedStream()
    {
        // arrange
        var source = new DisposalTrackingStream(Archive(new ArchiveEntry("subtitle.srt", Srt("first cue"))).ToArray());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // act
        await Should.ThrowAsync<OperationCanceledException>(() =>
            ZipSubtitleArchiveReader.ReadAsync(source, StandardLimits, ReleaseName, cancellation.Token, leaveStreamOpen: false));

        // assert
        source.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Read_CompressedCapRejection_DisposesOwnedStream()
    {
        // arrange
        var bytes = Archive(new ArchiveEntry("subtitle.srt", Srt("first cue"))).ToArray();
        var source = new DisposalTrackingStream(bytes);
        var limits = new ZipSubtitleArchiveLimits(bytes.Length - 1, 4_194_304, 32);

        // act
        var result = await ZipSubtitleArchiveReader.ReadAsync(source, limits, ReleaseName, CancellationToken.None, leaveStreamOpen: false);

        // assert
        result.FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.CompressedLimitExceeded);
        source.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Read_ConcurrentCalls_KeepLimitsAndSelectionIndependent()
    {
        // arrange
        using var first = Archive(new ArchiveEntry("subtitle.srt", Srt("first run")));
        using var second = Archive(new ArchiveEntry("subtitle.srt", Srt("second run")));

        // act
        var results = await Task.WhenAll(
            ZipSubtitleArchiveReader.ReadAsync(first, StandardLimits, ReleaseName, CancellationToken.None),
            ZipSubtitleArchiveReader.ReadAsync(second, new ZipSubtitleArchiveLimits(64, 128, 32), ReleaseName, CancellationToken.None));

        // assert
        Encoding.UTF8.GetString(Payload(results[0])).ShouldContain("first run");
        results[1].FailureReason.ShouldBe(ZipSubtitleArchiveFailureReason.CompressedLimitExceeded);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Read_ExactStemWinsRegardlessOfEntryOrder(int seed)
    {
        var entries = new[]
        {
            new ArchiveEntry("unrelated.srt", Srt("unrelated", 60)),
            new ArchiveEntry("alpha.beta.2024.srt", Srt("exact")),
            new ArchiveEntry("alpha.beta.other.srt", Srt("shared")),
        };

        return Selects(entries, Permute(entries, seed), "exact");
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Read_SharedTokensWinOverLargerPayloadRegardlessOfEntryOrder(int seed)
    {
        var entries = new[]
        {
            new ArchiveEntry("unrelated.srt", Srt("larger", 80)),
            new ArchiveEntry("alpha.beta.other.srt", Srt("shared")),
            new ArchiveEntry("alpha.srt", Srt("single")),
        };

        return Selects(entries, Permute(entries, seed), "shared");
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Read_LargestPayloadWinsOnEqualNameRanksRegardlessOfEntryOrder(int seed)
    {
        var entries = new[]
        {
            new ArchiveEntry("a.srt", Srt("small")),
            new ArchiveEntry("b.srt", Srt("large", 60)),
            new ArchiveEntry("c.srt", Srt("medium", 30)),
        };

        return Selects(entries, Permute(entries, seed), "large");
    }

    [Property(MaxTest = 50)]
    [Trait("Category", "Property")]
    public bool Read_CompressedLimitBoundary_AcceptsExactlyAtCapAndRejectsOneByteBelow(int seed)
    {
        using var source = Archive(new ArchiveEntry("subtitle.srt", Srt($"cue {Math.Abs((long)seed)}")));
        var atCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(source.Length, 4_194_304, 32), ReleaseName, CancellationToken.None).Result;
        source.Position = 0;
        var belowCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(source.Length - 1, 4_194_304, 32), ReleaseName, CancellationToken.None).Result;

        return atCap.IsSuccess
            && belowCap.FailureReason == ZipSubtitleArchiveFailureReason.CompressedLimitExceeded;
    }

    [Property(MaxTest = 50)]
    [Trait("Category", "Property")]
    public bool Read_ExpandedLimitBoundary_AcceptsExactlyAtCapAndRejectsOneByteBelow(int seed)
    {
        var payload = Srt($"cue {Math.Abs((long)seed)}");
        using var source = Archive(new ArchiveEntry("subtitle.srt", payload));
        var size = Encoding.UTF8.GetByteCount(payload);
        var atCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(1_048_576, size, 32), ReleaseName, CancellationToken.None).Result;
        source.Position = 0;
        var belowCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(1_048_576, size - 1, 32), ReleaseName, CancellationToken.None).Result;

        return atCap.IsSuccess
            && belowCap.FailureReason == ZipSubtitleArchiveFailureReason.ExpandedLimitExceeded;
    }

    [Property(MaxTest = 50)]
    [Trait("Category", "Property")]
    public bool Read_EntryLimitBoundary_AcceptsExactlyAtCapAndRejectsOneEntryMore()
    {
        var entries = new[]
        {
            new ArchiveEntry("subtitle.srt", Srt("first")),
            new ArchiveEntry("notes.txt", "notes"),
        };
        using var source = Archive(entries);
        var atCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(1_048_576, 4_194_304, entries.Length), ReleaseName, CancellationToken.None).Result;
        source.Position = 0;
        var belowCap = ZipSubtitleArchiveReader.ReadAsync(source, new ZipSubtitleArchiveLimits(1_048_576, 4_194_304, entries.Length - 1), ReleaseName, CancellationToken.None).Result;

        return atCap.IsSuccess
            && belowCap.FailureReason == ZipSubtitleArchiveFailureReason.EntryLimitExceeded;
    }

    private static bool Selects(
        ArchiveEntry[] expectedEntries,
        ArchiveEntry[] reorderedEntries,
        string expectedMarker)
    {
        using var expectedSource = Archive(expectedEntries);
        using var reorderedSource = Archive(reorderedEntries);
        var expected = ZipSubtitleArchiveReader.ReadAsync(expectedSource, StandardLimits, ReleaseName, CancellationToken.None).Result;
        var actual = ZipSubtitleArchiveReader.ReadAsync(reorderedSource, StandardLimits, ReleaseName, CancellationToken.None).Result;

        return expected.IsSuccess
            && actual.IsSuccess
            && Encoding.UTF8.GetString(Payload(actual)).Contains(expectedMarker, StringComparison.Ordinal);
    }

    private static ArchiveEntry[] Permute(ArchiveEntry[] entries, int seed)
    {
        var permuted = entries.ToArray();
        var magnitude = (uint)seed;
        for (var index = permuted.Length - 1; index > 0; index--)
        {
            var swap = (int)((magnitude + (uint)index * 2_654_435_761u) % (uint)(index + 1));
            (permuted[index], permuted[swap]) = (permuted[swap], permuted[index]);
        }

        return permuted;
    }

    private static byte[] Payload(ZipSubtitleArchiveResult result) =>
        result.Content ?? throw new InvalidOperationException("Expected selected SRT bytes.");

    private static string Srt(string text, int padding = 0) =>
        string.Concat("1\n00:00:01,000 --> 00:00:03,500\n", text, padding <= 0 ? "\n" : new string('x', padding));

    private static MemoryStream Archive(params ArchiveEntry[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                using var writer = new StreamWriter(
                    archive.CreateEntry(entry.Name, CompressionLevel.Optimal).Open(),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(entry.Content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private readonly record struct ArchiveEntry(string Name, string Content);

    private sealed class DisposalTrackingStream : MemoryStream
    {
        public DisposalTrackingStream(byte[] bytes)
            : base(bytes, writable: false)
        {
        }

        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class UnreliableLengthStream : Stream
    {
        private readonly MemoryStream inner;

        public UnreliableLengthStream(byte[] bytes) => inner = new MemoryStream(bytes, writable: false);

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => 0;

        public override long Position
        {
            get => inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
