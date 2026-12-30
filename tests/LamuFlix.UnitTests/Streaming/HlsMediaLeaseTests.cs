using System.IO;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsMediaLeaseTests
{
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
