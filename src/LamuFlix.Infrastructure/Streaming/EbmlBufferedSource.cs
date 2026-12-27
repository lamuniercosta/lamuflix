using System;

namespace LamuFlix.Infrastructure.Streaming;

// Each inner read is a round trip on the mounted library, so sequential access is batched.
internal sealed class EbmlBufferedSource(IEbmlByteSource inner) : IEbmlByteSource
{
    private const int MinimumBlock = 4 * 1024;
    private const int MaximumBlock = 256 * 1024;
    private byte[] buffer = [];
    private long bufferStart;
    private int bufferLength;
    private int blockSize = MinimumBlock;

    public long Length => inner.Length;

    public int Read(long offset, Span<byte> destination)
    {
        if (!TryRequest(offset, destination.Length, out var count))
        {
            return 0;
        }

        if (TryCopyBuffered(offset, destination, count))
        {
            return count;
        }

        if (destination.Length >= MaximumBlock)
        {
            return Fill(offset, destination[..count]);
        }

        Refill(offset, destination.Length);
        return CopyBuffered(destination, count);
    }

    public void Dispose() => inner.Dispose();

    private bool TryRequest(long offset, int length, out int count)
    {
        count = 0;
        if (length == 0 || offset < 0 || offset >= Length)
        {
            return false;
        }

        count = (int)Math.Min(length, Length - offset);
        return true;
    }

    private bool TryCopyBuffered(long offset, Span<byte> destination, int count)
    {
        if (bufferLength == 0 || offset < bufferStart || offset + count > bufferStart + bufferLength)
        {
            return false;
        }

        buffer.AsSpan((int)(offset - bufferStart), count).CopyTo(destination);
        return true;
    }

    private int CopyBuffered(Span<byte> destination, int count)
    {
        var available = Math.Min(count, bufferLength);
        buffer.AsSpan(0, available).CopyTo(destination);
        return available;
    }

    private void Refill(long offset, int wanted)
    {
        var next = NextBlockSize(offset, wanted);
        buffer = [];
        bufferStart = offset;
        bufferLength = 0;
        blockSize = next;
        var data = new byte[(int)Math.Min(blockSize, Length - offset)];
        var filled = Fill(offset, data);
        if (filled == 0)
        {
            return;
        }

        buffer = data;
        bufferLength = filled;
    }

    private int NextBlockSize(long offset, int wanted)
    {
        var forward = bufferLength > 0
            && offset >= bufferStart
            && offset <= bufferStart + bufferLength;
        var next = forward ? Math.Min(blockSize * 2, MaximumBlock) : MinimumBlock;
        return Math.Min(Math.Max(next, wanted), MaximumBlock);
    }

    private int Fill(long offset, Span<byte> destination)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = inner.Read(offset + total, destination[total..]);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
