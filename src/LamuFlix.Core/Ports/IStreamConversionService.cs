using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Ports;

public interface IStreamConversionService
{
    Task<bool> NeedsHlsAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task<HlsPlaylistResult> GetHlsPlaylistAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task<HlsMediaLease> OpenHlsMediaAsync(
        int movieId,
        string sourcePath,
        int audioOrdinal,
        string fileName,
        int segmentIndex,
        CancellationToken cancellationToken = default);

    Task CleanupAsync(CancellationToken cancellationToken = default);
}

public sealed record HlsPlaylistResult(
    string Content,
    string ContentType,
    string SourceVersion,
    int AudioOrdinal,
    int SegmentCount);

public sealed class HlsMediaLease : IDisposable
{
    private bool disposed;

    public HlsMediaLease(Stream stream)
    {
        Stream = stream ?? throw new ArgumentNullException(nameof(stream));
    }

    public Stream Stream { get; }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Stream.Dispose();
    }
}
