using System;
using System.IO;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsMediaLeaseTests
{
    [Fact]
    public void Constructor_NullStream_ThrowsArgumentNullException()
    {
        // arrange
        Stream? stream = null;

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed // null is the guarded input under test.
        var action = () => new HlsMediaLease(stream!);

        // assert
        Should.Throw<ArgumentNullException>(action);
    }

    [Fact]
    public void Constructor_ValidStream_ExposesSameStream()
    {
        // arrange
        using var stream = new MemoryStream();

        // act
        using var lease = new HlsMediaLease(stream);

        // assert
        lease.Stream.ShouldBeSameAs(stream);
    }

    [Fact]
    public void Dispose_DisposesUnderlyingStream()
    {
        // arrange
        var stream = new CountingStream();
        var lease = new HlsMediaLease(stream);

        // act
        lease.Dispose();

        // assert
        stream.DisposeCount.ShouldBe(1);
    }

    [Fact]
    public void Dispose_CalledTwice_DisposesUnderlyingStreamOnce()
    {
        // arrange
        var stream = new CountingStream();
        var lease = new HlsMediaLease(stream);

        // act
        lease.Dispose();
        lease.Dispose();

        // assert
        stream.DisposeCount.ShouldBe(1);
    }

    private sealed class CountingStream : MemoryStream
    {
        public int DisposeCount { get; private set; }

        protected override void Dispose(bool disposing)
        {
            DisposeCount++;
            base.Dispose(disposing);
        }
    }
}
