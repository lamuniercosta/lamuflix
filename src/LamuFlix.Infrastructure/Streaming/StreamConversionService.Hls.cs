using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;

namespace LamuFlix.Infrastructure.Streaming;

public sealed partial class StreamConversionService
{
    private const int PlaylistWaitSeconds = 10;
    private const int SegmentWaitSeconds = 20;

    private KeyframeSource? hlsKeyframes;
    private HlsSegmentStore? hlsStore;
    private HlsRunScheduler? hlsScheduler;

    private void InitializeHls()
    {
        var hlsGate = new SemaphoreConcurrencyGate(options.MaxConcurrentConversions);
        hlsStore = new HlsSegmentStore(scratchRoot, timeProvider, logger);
        hlsKeyframes = new KeyframeSource(
            scratchRoot,
            runner,
            logger,
            timeProvider,
            hlsGate,
            thumbnailOptions.FfmpegPath,
            options.KeyframeScanTimeout);
        hlsScheduler = new HlsRunScheduler(
            hlsGate,
            runner,
            hlsStore,
            timeProvider,
            logger,
            thumbnailOptions.FfmpegPath);
    }

    public async Task<bool> NeedsHlsAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullPath = Path.GetFullPath(sourcePath);
        var version = GetVersion(fullPath);
        var selection = await ProbeAsync(movieId, version, fullPath, cancellationToken).ConfigureAwait(false);
        return HlsCodecRouting.For(selection.Codec) == HlsCodecRoute.Hls;
    }

    public async Task<HlsPlaylistResult> GetHlsPlaylistAsync(
        int movieId,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullPath = Path.GetFullPath(sourcePath);
        var sourceVersion = GetVersion(fullPath);
        var version = SourceVersionIdentity.Compute(
            sourceVersion.Path,
            sourceVersion.Length,
            sourceVersion.LastWriteTicks);
        var selection = await ProbeAsync(movieId, sourceVersion, fullPath, cancellationToken).ConfigureAwait(false);
        if (HlsCodecRouting.For(selection.Codec) != HlsCodecRoute.Hls)
        {
            throw new HlsDirectPlayException();
        }

        var index = await GetIndexAsync(movieId, fullPath, version, cancellationToken).ConfigureAwait(false);
        return new HlsPlaylistResult(
            HlsPlaylistBuilder.Build(index),
            "application/vnd.apple.mpegurl",
            version,
            selection.AudioOrdinal,
            index.Count);
    }

    public async Task<HlsMediaLease> OpenHlsMediaAsync(
        int movieId,
        string sourcePath,
        int audioOrdinal,
        string fileName,
        int segmentIndex,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var fullPath = Path.GetFullPath(sourcePath);
        var sourceVersion = GetVersion(fullPath);
        var version = SourceVersionIdentity.Compute(
            sourceVersion.Path,
            sourceVersion.Length,
            sourceVersion.LastWriteTicks);
        var key = new HlsMediaKey(version, audioOrdinal);
        var store = hlsStore ?? throw new InvalidOperationException("HLS segment store is not initialized.");
        var scheduler = hlsScheduler ?? throw new InvalidOperationException("HLS scheduler is not initialized.");

        string path;
        if (fileName == "init.mp4")
        {
            path = store.TryResolveFinalFile(key, fileName, out var init)
                ? init
                : await scheduler.WaitForInitAsync(key, TimeSpan.FromSeconds(SegmentWaitSeconds), cancellationToken)
                    .ConfigureAwait(false);
        }
        else if (TryParseSegmentName(fileName, out segmentIndex))
        {
            var index = await GetIndexAsync(movieId, fullPath, version, cancellationToken).ConfigureAwait(false);
            path = await scheduler
                .RequestSegmentAsync(movieId, fullPath, key, segmentIndex, index, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            throw new HlsMediaNotFoundException();
        }

        store.Touch(key);
        var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            4096,
            FileOptions.SequentialScan);
        return new HlsMediaLease(stream);
    }

    private void CleanupHls()
    {
        if (hlsScheduler is not null)
        {
            hlsScheduler.CheckStopRules();
        }

        if (hlsStore is null)
        {
            return;
        }

        hlsStore.DeleteIdle(options.IdleExpiry);
        while (hlsStore.TotalBytes > options.ScratchSizeLimitBytes)
        {
            var victim = hlsStore.EvictionCandidate();
            if (victim is null)
            {
                break;
            }

            hlsStore.DeleteDirectory(victim.Value);
        }

        while (hlsScheduler is not null && hlsStore.TotalBytes > options.ScratchSizeLimitBytes)
        {
            if (!hlsScheduler.TrimActiveAhead())
            {
                break;
            }
        }

        TrimSidecars(hlsStore);
    }

    private void TrimSidecars(HlsSegmentStore store)
    {
        foreach (var sidecar in store.SidecarsOldestFirst())
        {
            if (store.TotalBytes <= options.ScratchSizeLimitBytes)
            {
                break;
            }

            HlsSegmentStore.DeleteSidecar(sidecar);
            hlsKeyframes?.Invalidate(Path.GetFileNameWithoutExtension(sidecar));
        }
    }

    private async Task<KeyframeIndex> GetIndexAsync(
        int movieId,
        string sourcePath,
        string version,
        CancellationToken cancellationToken)
    {
        var source = hlsKeyframes ?? throw new InvalidOperationException("HLS keyframe source is not initialized.");
        var cached = source.Cached(version);
        if (cached is not null)
        {
            return cached;
        }

        var index = await source
            .TryGetAsync(movieId, sourcePath, TimeSpan.FromSeconds(PlaylistWaitSeconds), cancellationToken)
            .ConfigureAwait(false);
        return index ?? throw new HlsPreparingException();
    }

    private static bool TryParseSegmentName(string fileName, out int segment)
    {
        segment = 0;
        const string Prefix = "seg-";
        const string Suffix = ".m4s";
        if (!fileName.StartsWith(Prefix, StringComparison.Ordinal)
            || !fileName.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = fileName[Prefix.Length..^Suffix.Length];
        return digits.Length > 0
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out segment);
    }
}
