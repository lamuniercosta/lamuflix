using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using IoDirectory = System.IO.Directory;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed class HlsSegmentStore
{
    private readonly string mediaRoot;
    private readonly TimeProvider timeProvider;
    private readonly ILogger logger;
    private readonly Lock gate = new();
    private readonly Dictionary<HlsMediaKey, DirectoryState> directories = [];
    private readonly Dictionary<Guid, HlsMediaKey> writers = [];

    public HlsSegmentStore(string scratchRoot, TimeProvider timeProvider, ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scratchRoot);
        mediaRoot = Path.Combine(Path.GetFullPath(scratchRoot), "hls");
        SidecarRoot = Path.Combine(Path.GetFullPath(scratchRoot), "hls-sidecars");
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        IoDirectory.CreateDirectory(mediaRoot);
        IoDirectory.CreateDirectory(SidecarRoot);
        StartupWipe();
    }

    public string MediaRoot => mediaRoot;

    public string SidecarRoot { get; }

    public event Action<HlsMediaKey, string>? SegmentPublished;

    public IReadOnlyList<HlsMediaKey> Keys
    {
        get
        {
            lock (gate)
            {
                return [.. directories.Keys];
            }
        }
    }

    public long TotalBytes
    {
        get
        {
            lock (gate)
            {
                return directories.Values.Sum(state => state.FinalBytes + state.TempBytes + state.ReservedBytes)
                    + SidecarBytes;
            }
        }
    }

    public string? OldestSidecar()
    {
        try
        {
            return IoDirectory.Exists(SidecarRoot)
                ? IoDirectory.EnumerateFiles(SidecarRoot)
                    .OrderBy(path => new FileInfo(path).LastWriteTimeUtc)
                    .ThenBy(path => path, StringComparer.Ordinal)
                    .FirstOrDefault()
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void DeleteSidecar(string sidecarPath)
    {
        try
        {
            File.Delete(sidecarPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A locked sidecar is retried on the next cleanup pass.
        }
    }

    private long SidecarBytes
    {
        get
        {
            try
            {
                return IoDirectory.Exists(SidecarRoot)
                    ? IoDirectory.EnumerateFiles(SidecarRoot).Sum(path => new FileInfo(path).Length)
                    : 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    public string Directory(HlsMediaKey key) => Path.Combine(
        mediaRoot,
        key.VersionHash,
        key.AudioOrdinal.ToString(CultureInfo.InvariantCulture));

    public string InitPath(HlsMediaKey key) => Path.Combine(Directory(key), "init.mp4");

    public string SegmentPath(HlsMediaKey key, int segment) =>
        Path.Combine(Directory(key), "seg-" + segment.ToString(CultureInfo.InvariantCulture) + ".m4s");

    public string TempPath(HlsMediaKey key, string fileName) => Path.Combine(Directory(key), fileName);

    public bool TryResolveFinalFile(HlsMediaKey key, string fileName, out string path)
    {
        path = string.Empty;
        if (!IsFinalName(fileName))
        {
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(Directory(key), fileName));
        var root = Path.GetFullPath(Directory(key)) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(root, StringComparison.Ordinal) || !File.Exists(candidate))
        {
            return false;
        }

        path = candidate;
        return true;
    }

    public string WriteFinal(HlsMediaKey key, string fileName, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (!IsFinalName(fileName))
        {
            throw new ArgumentException("Only final media names may be published.", nameof(fileName));
        }

        var path = Path.Combine(Directory(key), fileName);
        var parent = Path.GetDirectoryName(path)
            ?? throw new ArgumentException("The final media name needs a parent path.", nameof(fileName));
        IoDirectory.CreateDirectory(parent);
        var previousLength = File.Exists(path) ? new FileInfo(path).Length : 0;
        File.WriteAllBytes(path, content);
        lock (gate)
        {
            State(key).FinalBytes += content.Length - previousLength;
        }

        SegmentPublished?.Invoke(key, fileName);
        return path;
    }

    public void PublishTemp(HlsMediaKey key, string tempPath, string finalPath)
    {
        if (!IsFinalName(Path.GetFileName(finalPath)))
        {
            throw new ArgumentException("Only final media names may be published.", nameof(finalPath));
        }

        var parent = Path.GetDirectoryName(finalPath)
            ?? throw new ArgumentException("The final media name needs a parent path.", nameof(finalPath));
        IoDirectory.CreateDirectory(parent);
        var length = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        File.Move(tempPath, finalPath, overwrite: true);
        lock (gate)
        {
            var state = State(key);
            state.TempBytes = Math.Max(0, state.TempBytes - length);
            state.ReservedBytes = Math.Max(0, state.ReservedBytes - length);
            state.FinalBytes += length;
        }

        SegmentPublished?.Invoke(key, Path.GetFileName(finalPath));
    }

    public void ReserveTemp(HlsMediaKey key, string tempPath)
    {
        var length = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        lock (gate)
        {
            State(key).TempBytes += length;
        }
    }

    public void ReleaseTemp(HlsMediaKey key, string tempPath)
    {
        var length = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        lock (gate)
        {
            var state = State(key);
            state.TempBytes = Math.Max(0, state.TempBytes - length);
            state.ReservedBytes = Math.Max(0, state.ReservedBytes - length);
        }
    }

    public void ReserveBytes(HlsMediaKey key, long bytes)
    {
        lock (gate)
        {
            State(key).ReservedBytes += Math.Max(0, bytes);
        }
    }

    public void ReleaseBytes(HlsMediaKey key, long bytes)
    {
        lock (gate)
        {
            State(key).ReservedBytes = Math.Max(0, State(key).ReservedBytes - Math.Max(0, bytes));
        }
    }

    public void DeletePartial(HlsMediaKey key, string tempPath)
    {
        var length = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        lock (gate)
        {
            var state = State(key);
            state.TempBytes = Math.Max(0, state.TempBytes - length);
            state.ReservedBytes = Math.Max(0, state.ReservedBytes - length);
        }
    }

    public void Touch(HlsMediaKey key)
    {
        lock (gate)
        {
            State(key).LastRequest = timeProvider.GetUtcNow();
        }
    }

    public DateTimeOffset LastRequest(HlsMediaKey key)
    {
        lock (gate)
        {
            return State(key).LastRequest;
        }
    }

    public bool IsIdleTracked(HlsMediaKey key)
    {
        lock (gate)
        {
            return directories.ContainsKey(key);
        }
    }

    public void BeginWriter(HlsMediaKey key, Guid writerId)
    {
        lock (gate)
        {
            writers[writerId] = key;
            State(key).Writers++;
        }
    }

    public void EndWriter(HlsMediaKey key, Guid writerId)
    {
        lock (gate)
        {
            if (writers.Remove(writerId) && directories.TryGetValue(key, out var state))
            {
                state.Writers = Math.Max(0, state.Writers - 1);
            }
        }
    }

    public bool HasWriters(HlsMediaKey? key = null)
    {
        lock (gate)
        {
            return key is null
                ? writers.Count > 0
                : directories.TryGetValue(key.Value, out var state) && state.Writers > 0;
        }
    }

    public void StartupWipe()
    {
        lock (gate)
        {
            if (writers.Count > 0)
            {
                throw new InvalidOperationException("Cannot wipe HLS media while an owned writer is active.");
            }
        }

        var removed = 0;
        foreach (var directory in IoDirectory.EnumerateDirectories(mediaRoot))
        {
            try
            {
                IoDirectory.Delete(directory, recursive: true);
                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("HLS media wipe could not remove an owned directory.", exception);
            }
        }

        var sidecars = IoDirectory.Exists(SidecarRoot) ? IoDirectory.EnumerateFiles(SidecarRoot).Count() : 0;
        lock (gate)
        {
            directories.Clear();
        }

        if (removed > 0 || sidecars > 0)
        {
            HlsStreamingLog.StartupWipe(logger, removed, sidecars);
        }
    }

    public void DeleteIdle(TimeSpan idleAfter)
    {
        var now = timeProvider.GetUtcNow();
        List<HlsMediaKey> expired;
        lock (gate)
        {
            expired = [.. directories
                .Where(entry => entry.Value.Writers == 0 && now - entry.Value.LastRequest >= idleAfter)
                .Select(entry => entry.Key)];
        }

        foreach (var key in expired)
        {
            DeleteDirectory(key);
            HlsStreamingLog.IdleCleanup(logger, key.VersionHash, key.AudioOrdinal);
        }
    }

    public HlsMediaKey? EvictionCandidate(HlsMediaKey? except = null)
    {
        lock (gate)
        {
            return directories
                .Where(entry => entry.Key != except && entry.Value.Writers == 0)
                .OrderBy(entry => entry.Value.LastRequest)
                .ThenBy(entry => entry.Key.VersionHash, StringComparer.Ordinal)
                .Select(entry => (HlsMediaKey?)entry.Key)
                .FirstOrDefault();
        }
    }

    public void DeleteDirectory(HlsMediaKey key)
    {
        long bytes;
        lock (gate)
        {
            if (!directories.Remove(key, out var state))
            {
                return;
            }

            bytes = state.FinalBytes + state.TempBytes + state.ReservedBytes;
        }

        try
        {
            if (IoDirectory.Exists(Directory(key)))
            {
                IoDirectory.Delete(Directory(key), recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A directory locked by a reader is retried on the next cleanup pass.
        }

        HlsStreamingLog.StorageEvicted(logger, key.VersionHash, key.AudioOrdinal, bytes);
    }

    public void Trim(HlsMediaKey key, int keepFrom, int keepThrough)
    {
        var path = Directory(key);
        if (!IoDirectory.Exists(path))
        {
            return;
        }

        long removed = 0;
        try
        {
            foreach (var file in IoDirectory.EnumerateFiles(path))
            {
                var name = Path.GetFileName(file);
                if (!TryParseSegment(name, out var segment) || (segment >= keepFrom && segment <= keepThrough))
                {
                    continue;
                }

                try
                {
                    var length = new FileInfo(file).Length;
                    File.Delete(file);
                    removed += length;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // A locked segment is retried on the next cleanup pass.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A concurrent delete invalidates the enumeration; the next pass retries.
        }

        lock (gate)
        {
            if (directories.TryGetValue(key, out var state))
            {
                state.FinalBytes = Math.Max(0, state.FinalBytes - removed);
            }
        }
    }

    private DirectoryState State(HlsMediaKey key)
    {
        if (!directories.TryGetValue(key, out var state))
        {
            state = new DirectoryState { LastRequest = timeProvider.GetUtcNow() };
            directories[key] = state;
        }

        return state;
    }

    private static bool IsFinalName(string name) =>
        name == "init.mp4" || (TryParseSegment(name, out _) && name.EndsWith(".m4s", StringComparison.Ordinal));

    private static bool TryParseSegment(string name, out int segment)
    {
        segment = 0;
        const string Prefix = "seg-";
        const string Suffix = ".m4s";
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = name[Prefix.Length..^Suffix.Length];
        return digits.Length > 0
            && digits.All(char.IsAsciiDigit)
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out segment);
    }

    private sealed class DirectoryState
    {
        public long FinalBytes { get; set; }

        public long TempBytes { get; set; }

        public long ReservedBytes { get; set; }

        public int Writers { get; set; }

        public DateTimeOffset LastRequest { get; set; }
    }
}
