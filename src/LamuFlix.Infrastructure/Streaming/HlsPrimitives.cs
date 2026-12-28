// ReSharper disable NotAccessedPositionalProperty.Global
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed record KeyframeIndex(IReadOnlyList<double> Keyframes, double Duration)
{
    public int Count => Keyframes.Count;

    public double Start(int segment) => segment == 0 ? 0 : Keyframes[segment];

    public double End(int segment) => segment + 1 < Keyframes.Count ? Keyframes[segment + 1] : Duration;
}

internal enum CuesReadStatus
{
    Ok,
    MissingCues,
    NoVideoCue,
    UnusableBounds,
    Invalid,
}

internal sealed record CuesReadResult(CuesReadStatus Status, KeyframeIndex? Index, string Reason)
{
    public static CuesReadResult Fail(CuesReadStatus status, string reason) => new(status, null, reason);
}

internal enum Mp4ReadStatus
{
    Ok,
    NotMp4,
    Invalid,
    Unusable,
}

internal sealed record Mp4ReadResult(Mp4ReadStatus Status, KeyframeIndex? Index, string Reason)
{
    public static Mp4ReadResult Fail(Mp4ReadStatus status, string reason) => new(status, null, reason);
}

internal interface IEbmlByteSource : IDisposable
{
    long Length { get; }

    int Read(long offset, Span<byte> destination);
}

internal sealed class EbmlMemorySource(byte[] bytes) : IEbmlByteSource
{
    public long Length => bytes.Length;

    public int Read(long offset, Span<byte> destination)
    {
        var available = (int)Math.Min(destination.Length, Math.Max(0, Length - offset));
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

internal sealed class EbmlFileSource : IEbmlByteSource
{
    private readonly SafeFileHandle handle;

    public EbmlFileSource(string path)
    {
        handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Length = RandomAccess.GetLength(handle);
    }

    public long Length { get; }

    public int Read(long offset, Span<byte> destination) =>
        RandomAccess.Read(handle, destination, offset);

    public void Dispose() => handle.Dispose();
}

internal readonly record struct HlsMediaKey(string VersionHash, int AudioOrdinal);

public sealed class HlsBusyException(string message = "The stream is busy.") : Exception(message);

public sealed class HlsGenerationFailedException(string message = "Stream generation failed.")
    : Exception(message);

public sealed class HlsPreparingException(string message = "The stream is preparing.")
    : Exception(message);

public sealed class HlsDirectPlayException(string message = "Direct play is required.")
    : Exception(message);

public sealed class HlsRequiredException(string message = "HLS playback is required.")
    : Exception(message);

public sealed class HlsMediaNotFoundException(string message = "The stream segment was not found.")
    : Exception(message);
