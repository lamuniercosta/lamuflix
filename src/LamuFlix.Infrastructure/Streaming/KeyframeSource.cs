// ReSharper disable MemberCanBePrivate.Global -- SidecarRoot is an intentional test seam for sidecar verification.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed class KeyframeSource(
    string scratchRoot,
    IProcessRunner runner,
    ILogger logger,
    TimeProvider timeProvider,
    IConcurrencyGate gate,
    string ffprobePath,
    TimeSpan scanTimeout,
    Func<string, IEbmlByteSource>? openSource = null)
{
    private readonly ConcurrentDictionary<string, KeyframeIndex> cueCache = new();
    private readonly ConcurrentDictionary<string, SharedScan<KeyframeIndex>> scans = new();
    private readonly Func<string, IEbmlByteSource> openCueSource =
        openSource ?? (path => new EbmlFileSource(path));
    private readonly ConcurrentDictionary<string, Lazy<Task<CuesReadResult>>> cueReads = new();

    internal string SidecarRoot => Path.Combine(scratchRoot, "hls-sidecars");

    public string SidecarPath(string versionHash) => Path.Combine(SidecarRoot, versionHash + ".json");

    public KeyframeIndex? Cached(string versionHash) =>
        cueCache.TryGetValue(versionHash, out var index) ? index : null;

    public void Invalidate(string versionHash)
    {
        cueCache.TryRemove(versionHash, out _);
        try
        {
            File.Delete(SidecarPath(versionHash));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a stale sidecar is ignored because its hash no longer matches.
        }
    }

    public static bool TryLoadSidecar(string path, string expectedHash, out KeyframeIndex? index)
    {
        index = null;
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var sidecar = JsonSerializer.Deserialize<KeyframeSidecar>(File.ReadAllText(path));
            if (sidecar is null
                || !string.Equals(sidecar.VersionHash, expectedHash, StringComparison.Ordinal)
                || sidecar.Index.Keyframes.Count == 0
                || sidecar.Index.Duration <= sidecar.Index.Keyframes[^1])
            {
                return false;
            }

            index = sidecar.Index;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public async Task<KeyframeIndex?> TryGetAsync(
        int movieId,
        string sourcePath,
        TimeSpan maxWait,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(sourcePath);
        var version = SourceVersionIdentity.FromFile(fullPath);
        if (cueCache.TryGetValue(version, out var cached))
        {
            return cached;
        }

        var cueIndex = await ReadCuesSharedAsync(movieId, version, fullPath, cancellationToken).ConfigureAwait(false);
        if (cueIndex is not null)
        {
            return cueIndex;
        }

        if (TryLoadSidecar(SidecarPath(version), version, out var sidecar))
        {
            return sidecar;
        }

        var sharedScan = scans.GetOrAdd(version, _ => new SharedScan<KeyframeIndex>());
        var scan = sharedScan.GetOrStartAsync(token => ScanAsync(movieId, version, fullPath, token));
        try
        {
            var (timedOut, index) = await HlsWait
                .WaitWithTimeoutAsync(scan, maxWait, timeProvider, cancellationToken)
                .ConfigureAwait(false);
            return timedOut ? null : index;
        }
        catch (Exception) when (scan.IsFaulted && !cancellationToken.IsCancellationRequested)
        {
            sharedScan.AcknowledgeFailure(scan);
            throw;
        }
    }

    private async Task<KeyframeIndex?> ReadCuesSharedAsync(
        int movieId,
        string version,
        string fullPath,
        CancellationToken cancellationToken)
    {
        // The read is shared, so one caller cancelling must not cancel it for the others; the caller's token stays on WaitAsync only.
        var cueTask = cueReads
            .GetOrAdd(
                version,
                _ => new Lazy<Task<CuesReadResult>>(() => Task.Run(() => ReadCues(movieId, version, fullPath), CancellationToken.None)))
            .Value;
        var cues = await cueTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        return cues.Status == CuesReadStatus.Ok && cues.Index is not null ? cues.Index : null;
    }

    private CuesReadResult ReadCues(int movieId, string version, string fullPath)
    {
        try
        {
            if (cueCache.TryGetValue(version, out var cached))
            {
                return new CuesReadResult(CuesReadStatus.Ok, cached, string.Empty);
            }

            using var source = new EbmlBufferedSource(openCueSource(fullPath));
            var cues = MatroskaCuesReader.TryRead(source);
            HlsStreamingLog.CuesRead(logger, movieId, version, cues.Status.ToString());
            if (cues.Status == CuesReadStatus.Ok && cues.Index is { } index)
            {
                cueCache[version] = index;
                return cues;
            }

            var mp4 = Mp4KeyframeReader.TryRead(source);
            HlsStreamingLog.Mp4Read(logger, movieId, version, mp4.Status.ToString());
            if (mp4.Status == Mp4ReadStatus.Ok && mp4.Index is { } mp4Index)
            {
                cueCache[version] = mp4Index;
                return new CuesReadResult(CuesReadStatus.Ok, mp4Index, string.Empty);
            }

            return cues;
        }
        finally
        {
            // ReSharper disable once CSharpWarnings::CS8601 -- the removed value is discarded, and the compiler accepts it.
            cueReads.TryRemove(version, out _);
        }
    }

    private async Task<KeyframeIndex> ScanAsync(
        int movieId,
        string version,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            HlsStreamingLog.ScanStarted(logger, movieId, version);
            var result = await runner.RunAsync(
                ResolveFfprobePath(),
                ScanArguments(sourcePath),
                scanTimeout,
                cancellationToken).ConfigureAwait(false);
            if (!result.Success
                || !KeyframeScanParser.TryParse(result.StandardOutput, out var index)
                || index is null)
            {
                var reason = result.FailureReason ?? "InvalidScanOutput";
                HlsStreamingLog.ScanFailed(logger, movieId, version, Redact(reason));
                throw new HlsGenerationFailedException($"Keyframe scan failed: {reason}");
            }

            SaveSidecar(version, index);
            HlsStreamingLog.ScanCompleted(logger, movieId, version, index.Keyframes.Count);
            return index;
        }
        finally
        {
            gate.Release();
        }
    }

    private void SaveSidecar(string version, KeyframeIndex index)
    {
        var path = SidecarPath(version);
        Directory.CreateDirectory(SidecarRoot);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new KeyframeSidecar(version, index)));
        File.Move(temp, path, overwrite: true);
    }

    private static IReadOnlyList<string> ScanArguments(string sourcePath) =>
    [
        "-v",
        "error",
        "-select_streams",
        "v:0",
        "-skip_frame",
        "nokey",
        "-show_entries",
        "frame=best_effort_timestamp_time:format=duration",
        "-of",
        "json",
        sourcePath,
    ];

    private string ResolveFfprobePath()
    {
        var directory = Path.GetDirectoryName(ffprobePath);
        if (string.IsNullOrEmpty(directory))
        {
            return "ffprobe";
        }

        return Path.Combine(directory, "ffprobe" + Path.GetExtension(ffprobePath));
    }

    private static string Redact(string value)
    {
        const int Maximum = 256;
        var trimmed = value.Replace('\r', ' ').Replace('\n', ' ');
        return trimmed.Length <= Maximum ? trimmed : trimmed[..Maximum];
    }
}
