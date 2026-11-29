// ReSharper disable NotAccessedPositionalProperty.Global
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Ports;

public interface IStreamConversionService
{
    Task<StreamConversionResult> PrepareAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task<StreamReaderLease> OpenReadAsync(
        StreamConversionResult prepared,
        CancellationToken cancellationToken = default);

    // Additive HLS members: Phase 4 migrates the API callers, T015 removes the whole-file members above.
    Task<bool> NeedsHlsAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task<HlsPlaylistResult> GetHlsPlaylistAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task<StreamReaderLease> OpenHlsMediaAsync(
        int movieId,
        string sourcePath,
        int audioOrdinal,
        string fileName,
        int segmentIndex,
        CancellationToken cancellationToken = default);
}

public sealed record HlsPlaylistResult(
    string Content,
    string ContentType,
    string SourceVersion,
    int AudioOrdinal,
    int SegmentCount);

public sealed record StreamConversionResult(string Path, bool Converted);

public sealed class StreamReaderLease : IDisposable
{
    private readonly Action? release;
    private bool disposed;

    public StreamReaderLease(Stream stream, Action? release = null)
    {
        Stream = stream ?? throw new ArgumentNullException(nameof(stream));
        this.release = release;
    }

    // ReSharper disable once MemberCanBePrivate.Global
    public Stream Stream { get; }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Stream.Dispose();
        release?.Invoke();
    }
}
