using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Infrastructure.Streaming;

public sealed class SubtitleTimingService : BackgroundService, ISubtitleTimingService
{
    private const string AlgorithmVersion = "subtitle-timing-v1";

    private readonly SubtitleTimingSampler sampler;
    private readonly ILogger<SubtitleTimingService> logger;
    private readonly TimeProvider timeProvider;
    private readonly string timingRoot;
    private readonly object gate = new();
    private readonly Dictionary<string, SubtitleTimingState> results = [];
    private readonly HashSet<string> failed = [];
    private readonly HashSet<string> inFlight = [];
    private readonly Queue<WorkItem> pending = [];
    private readonly SemaphoreSlim signal = new(0);

    public SubtitleTimingService(
        IOptions<StreamConversionOptions> options,
        IOptions<ThumbnailOptions> thumbnailOptions,
        IProcessRunner runner,
        IHostEnvironment environment,
        ILogger<SubtitleTimingService> logger,
        TimeProvider? timeProvider = null)
        : this(
            ResolveTimingRoot(options, environment),
            new SubtitleTimingSampler(
                runner ?? throw new ArgumentNullException(nameof(runner)),
                (thumbnailOptions ?? throw new ArgumentNullException(nameof(thumbnailOptions))).Value.FfmpegPath),
            logger,
            timeProvider)
    {
    }

    internal SubtitleTimingService(
        string timingRoot,
        SubtitleTimingSampler sampler,
        ILogger<SubtitleTimingService> logger,
        TimeProvider? timeProvider = null)
    {
        this.timingRoot = timingRoot ?? throw new ArgumentNullException(nameof(timingRoot));
        this.sampler = sampler ?? throw new ArgumentNullException(nameof(sampler));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        Directory.CreateDirectory(this.timingRoot);
    }

    internal string TimingRoot => timingRoot;

    public SubtitleTimingState GetOrStart(string videoPath, string subtitlePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(subtitlePath);
        if (!Path.IsPathFullyQualified(videoPath))
        {
            throw new ArgumentException("The video path must be fully qualified.", nameof(videoPath));
        }

        if (!Path.IsPathFullyQualified(subtitlePath))
        {
            throw new ArgumentException("The subtitle path must be fully qualified.", nameof(subtitlePath));
        }

        var key = TryComputeKey(videoPath, subtitlePath);
        return key is null ? UnclearState() : GetOrStartKeyed(key, videoPath, subtitlePath);
    }

    private SubtitleTimingState GetOrStartKeyed(string key, string videoPath, string subtitlePath)
    {
        lock (gate)
        {
            if (TryGetKnownLocked(key, out var known))
            {
                return known;
            }

            if (TryLoadStored(key, out var stored))
            {
                results[key] = stored;
                return stored;
            }

            EnqueueLocked(key, videoPath, subtitlePath);
            return MeasuringState();
        }
    }

    private bool TryGetKnownLocked(string key, out SubtitleTimingState state)
    {
        if (results.TryGetValue(key, out var stored))
        {
            state = stored;
            return true;
        }

        if (failed.Contains(key))
        {
            state = UnclearState();
            return true;
        }

        state = MeasuringState();
        return inFlight.Contains(key);
    }

    private void EnqueueLocked(string key, string videoPath, string subtitlePath)
    {
        if (!inFlight.Add(key))
        {
            return;
        }

        pending.Enqueue(new WorkItem(key, videoPath, subtitlePath));
        signal.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await signal.WaitAsync(stoppingToken).ConfigureAwait(false);
            await ProcessNextAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task ProcessNextAsync(CancellationToken stoppingToken)
    {
        WorkItem item;
        lock (gate)
        {
            if (pending.Count == 0)
            {
                return;
            }

            item = pending.Dequeue();
        }

        await MeasureItemAsync(item, stoppingToken).ConfigureAwait(false);
    }

    private async Task MeasureItemAsync(WorkItem item, CancellationToken stoppingToken)
    {
        var started = timeProvider.GetTimestamp();
        SubtitleTimingLog.Started(logger, item.Key);
        try
        {
            var outcome = await sampler.MeasureAsync(item.VideoPath, item.SubtitlePath, stoppingToken)
                .ConfigureAwait(false);
            CompleteItem(item.Key, outcome, started);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            FailItem(item.Key, exception);
        }
    }

    private void CompleteItem(string key, SubtitleTimingOutcome outcome, long started)
    {
        var state = outcome.Clear
            ? new SubtitleTimingState(SubtitleTimingStatus.Measured, outcome.DelayMs)
            : UnclearState();
        lock (gate)
        {
            results[key] = state;
            inFlight.Remove(key);
        }

        Persist(key, state);
        SubtitleTimingLog.Finished(
            logger,
            key,
            outcome.Kind,
            outcome.ShiftSeconds,
            outcome.Correlation,
            outcome.RivalCorrelation,
            outcome.AgreeingWindows,
            timeProvider.GetElapsedTime(started).TotalSeconds);
    }

    private void FailItem(string key, Exception exception)
    {
        lock (gate)
        {
            failed.Add(key);
            inFlight.Remove(key);
        }

        SubtitleTimingLog.Failed(logger, key, exception.GetType().Name);
    }

    private static SubtitleTimingState MeasuringState() => new(SubtitleTimingStatus.Measuring, 0);

    private static SubtitleTimingState UnclearState() => new(SubtitleTimingStatus.Unclear, 0);

    private string? TryComputeKey(string videoPath, string subtitlePath)
    {
        try
        {
            var videoVersion = SourceVersionIdentity.FromFile(Path.GetFullPath(videoPath));
            var subtitleVersion = SourceVersionIdentity.FromFile(Path.GetFullPath(subtitlePath));
            return ComputeKey(videoVersion, subtitleVersion);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            SubtitleTimingLog.KeyFailed(logger, exception.GetType().Name);
            return null;
        }
    }

    private static string ComputeKey(string videoVersion, string subtitleVersion)
    {
        var material = string.Concat(AlgorithmVersion, ":", videoVersion, ":", subtitleVersion);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
    }

    private bool TryLoadStored(string key, out SubtitleTimingState state)
    {
        state = UnclearState();
        var path = StoredPath(key);
        if (!File.Exists(path))
        {
            return false;
        }

        return TryParseStored(key, path, out state);
    }

    private static bool TryParseStored(string key, string path, out SubtitleTimingState state)
    {
        state = UnclearState();
        try
        {
            var stored = JsonSerializer.Deserialize<StoredTiming>(File.ReadAllText(path));
            if (stored is null || !string.Equals(stored.VersionHash, key, StringComparison.Ordinal))
            {
                return false;
            }

            return TryMapStored(stored, out state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static bool TryMapStored(StoredTiming stored, out SubtitleTimingState state)
    {
        state = UnclearState();
        if (string.Equals(stored.Status, "Measured", StringComparison.Ordinal))
        {
            state = new SubtitleTimingState(SubtitleTimingStatus.Measured, stored.DelayMs);
            return true;
        }

        return string.Equals(stored.Status, "Unclear", StringComparison.Ordinal);
    }

    private void Persist(string key, SubtitleTimingState state)
    {
        try
        {
            PersistOrThrow(key, state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SubtitleTimingLog.PersistFailed(logger, key, exception.GetType().Name);
        }
    }

    private void PersistOrThrow(string key, SubtitleTimingState state)
    {
        var path = StoredPath(key);
        var temp = string.Concat(path, ".tmp-", Guid.NewGuid().ToString("N"));
        var payload = JsonSerializer.Serialize(
            new StoredTiming(key, state.Status.ToString(), state.DelayMs));
        File.WriteAllText(temp, payload);
        File.Move(temp, path, overwrite: true);
    }

    private string StoredPath(string key) => Path.Combine(timingRoot, string.Concat(key, ".json"));

    private static string ResolveTimingRoot(
        IOptions<StreamConversionOptions> options,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var configured = options.Value.ScratchDirectory;
        var root = Path.IsPathRooted(configured)
            ? Path.GetFullPath(configured)
            : Path.GetFullPath(Path.Combine(ContentRoot(environment), configured));
        return Path.Combine(root, "subtitle-timing");
    }

    private static string ContentRoot(IHostEnvironment environment) =>
        string.IsNullOrWhiteSpace(environment.ContentRootPath)
            ? AppContext.BaseDirectory
            : environment.ContentRootPath;

    public override void Dispose()
    {
        signal.Dispose();
        base.Dispose();
    }

    private sealed record WorkItem(string Key, string VideoPath, string SubtitlePath);

    private sealed record StoredTiming(string VersionHash, string Status, int DelayMs);
}
