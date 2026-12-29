using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed class HlsRun(
    Guid id,
    int movieId,
    HlsMediaKey key,
    int startSegment,
    int playableStart,
    KeyframeIndex keyframes,
    DateTimeOffset startedAt)
{
    public Guid Id { get; } = id;

    public int MovieId { get; } = movieId;

    public string SourcePath { get; set; } = string.Empty;

    public HlsMediaKey Key { get; } = key;

    public int StartSegment { get; } = startSegment;

    public int PlayableStart { get; } = playableStart;

    public KeyframeIndex Keyframes { get; } = keyframes;

    public DateTimeOffset StartedAt { get; } = startedAt;

    public int HighestRequest { get; set; } = playableStart;

    public int FrontierSegment { get; set; } = playableStart;

    public double FrontierEnd { get; set; } = keyframes.Start(playableStart);

    public DateTimeOffset LastRequestAt { get; set; } = startedAt;

    public bool Stopped { get; set; }

    public bool Failed { get; set; }

    private int slotHeld = 1;

    public bool ReleaseSlotOnce() => Interlocked.Exchange(ref slotHeld, 0) == 1;

    public CancellationTokenSource GracefulCancellation { get; } = new();

    public CancellationTokenSource ForcefulCancellation { get; } = new();

    public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public HashSet<int> Finalized { get; } = [];
}

internal sealed class HlsRunScheduler(
    IConcurrencyGate gate,
    IProcessRunner runner,
    HlsSegmentStore store,
    TimeProvider timeProvider,
    ILogger logger,
    string ffmpegPath)
{
    private const int WaitSeconds = 20;
    private const int SilenceSeconds = 15;
    private const int AheadSeconds = 300;
    private const int RestartWithinSeconds = 120;
    private const double SeekMarginSeconds = 0.15;
    private const double TimestampOffsetSeconds = 10;
    private const double MinimumSeekGapSeconds = 0.2;
    private static readonly TimeSpan EscalationDelay = TimeSpan.FromSeconds(3);

    private readonly object sync = new();
    private readonly Dictionary<HlsMediaKey, HlsRun> active = [];
    private readonly Dictionary<HlsMediaKey, Frontier> frontiers = [];
    private readonly Dictionary<HlsMediaKey, byte[]> canonicalInits = [];
    private int escalations;

    public IReadOnlyList<HlsRun> Runs
    {
        get
        {
            lock (sync)
            {
                return [.. active.Values.OrderBy(run => run.StartedAt)];
            }
        }
    }

    public int Escalations => Volatile.Read(ref escalations);

    public Guid StartRun(
        int movieId,
        string sourcePath,
        HlsMediaKey key,
        int segment,
        KeyframeIndex keyframes) =>
        StartRunCore(movieId, sourcePath, key, segment, keyframes, preRoll: true).Id;

    public void NoteRequest(HlsMediaKey key, int segment, KeyframeIndex keyframes, int movieId = 0, string sourcePath = "")
    {
        store.Touch(key);
        lock (sync)
        {
            if (active.TryGetValue(key, out var run) && !run.Completion.Task.IsCompleted)
            {
                run.HighestRequest = Math.Max(run.HighestRequest, segment);
                run.LastRequestAt = timeProvider.GetUtcNow();
            }
            else
            {
                var requestedEnd = keyframes.Start(segment);
                frontiers[key] = frontiers.TryGetValue(key, out var previous)
                    && previous.End > 0
                    && requestedEnd >= previous.End
                    && requestedEnd - previous.End <= RestartWithinSeconds
                        ? previous with { LastRequestedEnd = requestedEnd }
                        : new Frontier(segment, requestedEnd, keyframes, movieId, sourcePath)
                        {
                            LastRequestedEnd = requestedEnd,
                        };
            }
        }
    }

    public double GetFrontier(HlsMediaKey key)
    {
        lock (sync)
        {
            return frontiers.TryGetValue(key, out var frontier) ? frontier.End : 0;
        }
    }

    public void ObserveFinalized(HlsMediaKey key, Guid runId, int segment, double end)
    {
        lock (sync)
        {
            if (!active.TryGetValue(key, out var run)
                || run.Id != runId
                || !run.Finalized.Add(segment))
            {
                return;
            }

            var contiguous = run.PlayableStart;
            while (run.Finalized.Contains(contiguous))
            {
                contiguous++;
            }

            run.FrontierSegment = Math.Max(run.PlayableStart, contiguous - 1);
            run.FrontierEnd = contiguous == 0 ? 0 : run.Keyframes.End(contiguous - 1);
            frontiers.TryGetValue(key, out var previous);
            frontiers[key] = new Frontier(
                run.FrontierSegment,
                run.FrontierEnd,
                run.Keyframes,
                run.MovieId,
                run.SourcePath)
            {
                LastRequestedEnd = previous?.LastRequestedEnd ?? run.FrontierEnd,
            };
        }
    }

    public bool ValidateInit(HlsMediaKey key, Guid runId, byte[] candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Length == 0)
        {
            return false;
        }

        lock (sync)
        {
            if (!canonicalInits.TryGetValue(key, out var canonical))
            {
                canonicalInits[key] = [.. candidate];
                return true;
            }

            return canonical.AsSpan().SequenceEqual(candidate);
        }
    }

    public HlsMediaKey? FurthestAheadActiveKey()
    {
        lock (sync)
        {
            return active.Values
                .Where(run => !run.Completion.Task.IsCompleted)
                .OrderByDescending(run => run.FrontierEnd - run.Keyframes.Start(run.HighestRequest))
                .Select(run => (HlsMediaKey?)run.Key)
                .FirstOrDefault();
        }
    }

    public void TrimBeyond(HlsMediaKey key, int keepThrough) => store.Trim(key, 0, keepThrough);

    public bool TrimActiveAhead()
    {
        HlsRun? victim;
        lock (sync)
        {
            victim = active.Values
                .Where(run => !run.Completion.Task.IsCompleted)
                .OrderByDescending(run => run.FrontierEnd - run.Keyframes.Start(run.HighestRequest))
                .FirstOrDefault();
        }

        if (victim is null)
        {
            return false;
        }

        var before = store.TotalBytes;
        store.Trim(victim.Key, 0, victim.FrontierSegment);
        return store.TotalBytes < before;
    }

    public void CheckStopRules()
    {
        var now = timeProvider.GetUtcNow();
        List<HlsRun> candidates;
        lock (sync)
        {
            candidates = [.. active.Values.Where(run => !run.Completion.Task.IsCompleted)];
        }

        foreach (var run in candidates)
        {
            var ahead = run.FrontierEnd - run.Keyframes.Start(run.HighestRequest);
            if (now - run.LastRequestAt >= TimeSpan.FromSeconds(SilenceSeconds))
            {
                _ = StopRunAsync(run.Key, run.Id, "silence");
            }
            else if (ahead > AheadSeconds)
            {
                _ = StopRunAsync(run.Key, run.Id, "ahead");
            }
        }

        List<KeyValuePair<HlsMediaKey, Frontier>> restarts;
        lock (sync)
        {
            restarts = [.. frontiers
                .Where(entry => !active.TryGetValue(entry.Key, out var run) || run.Completion.Task.IsCompleted)
                .Where(entry => entry.Value.End > 0
                    && entry.Value.End <= entry.Value.LastRequestedEnd
                    && entry.Value.LastRequestedEnd - entry.Value.End <= RestartWithinSeconds)];
        }

        foreach (var restart in restarts)
        {
            if (!gate.TryWait())
            {
                continue;
            }

            StartRunCore(
                restart.Value.MovieId,
                restart.Value.SourcePath,
                restart.Key,
                restart.Value.Segment,
                restart.Value.Keyframes,
                preRoll: false,
                slotAlreadyHeld: true);
        }
    }

    public async Task StopRunAsync(HlsMediaKey key, Guid runId, string reason)
    {
        HlsRun? run;
        lock (sync)
        {
            active.TryGetValue(key, out run);
        }

        if (run is null || run.Id != runId || run.Stopped)
        {
            return;
        }

        run.Stopped = true;
        NoteFrontier(run);
        await run.GracefulCancellation.CancelAsync();
        await using var escalationTimer = timeProvider.CreateTimer(
            _ => Escalate(run),
            null,
            EscalationDelay,
            Timeout.InfiniteTimeSpan);
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await run.Completion.Task.WaitAsync(guard.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            run.Failed = true;
            logger.LogWarning("HLS process exit was not observed within the leave bar.");
        }
        catch (OperationCanceledException) when (guard.IsCancellationRequested)
        {
            await run.Completion.Task.ConfigureAwait(false);
        }
        finally
        {
            RemovePartials(run);
            ReleaseSlot(run);
            HlsStreamingLog.RunStopped(logger, run.MovieId, run.Key.VersionHash, run.Key.AudioOrdinal, reason);
        }
    }

    public async Task<string> WaitForInitAsync(
        HlsMediaKey key,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var path = store.InitPath(key);
        if (File.Exists(path))
        {
            return path;
        }

        var (timedOut, _) = await HlsWait
            .WaitWithTimeoutAsync(PollForFileAsync(path, cancellationToken), timeout, timeProvider, cancellationToken)
            .ConfigureAwait(false);
        if (timedOut || !File.Exists(path))
        {
            throw new HlsBusyException("stream busy: init segment is not ready");
        }

        return path;
    }

    public async Task<string> RequestSegmentAsync(
        int movieId,
        string sourcePath,
        HlsMediaKey key,
        int segment,
        KeyframeIndex keyframes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        NoteRequest(key, segment, keyframes, movieId, sourcePath);
        var fileName = "seg-" + segment.ToString(CultureInfo.InvariantCulture) + ".m4s";
        var finalPath = store.SegmentPath(key, segment);
        if (store.TryResolveFinalFile(key, fileName, out _))
        {
            return finalPath;
        }

        var run = FindCoveringRun(key, segment, keyframes);
        if (run is null)
        {
            run = await AdmitAsync(movieId, sourcePath, key, segment, keyframes, cancellationToken)
                .ConfigureAwait(false);
        }

        HlsStreamingLog.SegmentWait(logger, movieId, key.VersionHash, key.AudioOrdinal, segment);
        var wait = WaitForMediaAsync(run, finalPath, cancellationToken);
        var (timedOut, _) = await HlsWait
            .WaitWithTimeoutAsync(wait, TimeSpan.FromSeconds(WaitSeconds), timeProvider, cancellationToken)
            .ConfigureAwait(false);
        if (timedOut)
        {
            throw new HlsBusyException("stream busy: segment wait timed out");
        }

        return finalPath;
    }

    private static async Task<bool> WaitForMediaAsync(
        HlsRun run,
        string finalPath,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            if (File.Exists(finalPath))
            {
                return true;
            }
            if (run.Failed)
            {
                throw new HlsGenerationFailedException("stream generation failed: ffmpeg run failed");
            }

            await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<bool> PollForFileAsync(string path, CancellationToken cancellationToken)
    {
        while (!File.Exists(path))
        {
            await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private async Task<HlsRun> AdmitAsync(
        int movieId,
        string sourcePath,
        HlsMediaKey key,
        int segment,
        KeyframeIndex keyframes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        HlsRun? replaceable;
        lock (sync)
        {
            replaceable = active.Values
                .Where(run => run.Key == key && !run.Completion.Task.IsCompleted)
                .OrderBy(run => run.LastRequestAt)
                .FirstOrDefault();
        }

        if (replaceable is not null)
        {
            await StopRunAsync(key, replaceable.Id, "replace").ConfigureAwait(false);
        }

        if (!gate.TryWait())
        {
            HlsStreamingLog.GateFull(logger, movieId, key.VersionHash, key.AudioOrdinal);
            throw new HlsBusyException("stream busy: no free gate slot");
        }

        return StartRunCore(movieId, sourcePath, key, segment, keyframes, preRoll: true, slotAlreadyHeld: true);
    }

    private HlsRun StartRunCore(
        int movieId,
        string sourcePath,
        HlsMediaKey key,
        int segment,
        KeyframeIndex keyframes,
        bool preRoll,
        bool slotAlreadyHeld = false)
    {
        if (!slotAlreadyHeld && !gate.TryWait())
        {
            throw new HlsBusyException("stream busy: no free gate slot");
        }

        var startSegment = ChooseStartSegment(segment, preRoll, keyframes);
        var playableStart = segment;
        var run = new HlsRun(
            Guid.NewGuid(),
            movieId,
            key,
            startSegment,
            playableStart,
            keyframes,
            timeProvider.GetUtcNow())
        {
            SourcePath = sourcePath,
        };
        lock (sync)
        {
            active[key] = run;
            frontiers[key] = new Frontier(run.FrontierSegment, run.FrontierEnd, keyframes, movieId, sourcePath)
            {
                LastRequestedEnd = run.FrontierEnd,
            };
        }

        store.BeginWriter(key, run.Id);
        HlsStreamingLog.RunStarted(logger, movieId, key.VersionHash, key.AudioOrdinal, startSegment);
        _ = RunProcessAsync(run, sourcePath);
        return run;
    }

    private async Task<ProcessResult> RunFfmpegAsync(HlsRun run, string sourcePath, string staging)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            run.GracefulCancellation.Token,
            run.ForcefulCancellation.Token);
        return await runner.RunAsync(
            ffmpegPath,
            BuildArguments(run, sourcePath, staging),
            Timeout.InfiniteTimeSpan,
            cancellation.Token,
            staging).ConfigureAwait(false);
    }

    private async Task RunProcessAsync(HlsRun run, string sourcePath)
    {
        var staging = Path.Combine(store.Directory(run.Key), ".stage-" + run.Id.ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            var pending = RunFfmpegAsync(run, sourcePath, staging);
            while (!pending.IsCompleted)
            {
                PublishProgress(run, staging);
                await Task.WhenAny(pending, Task.Delay(50, CancellationToken.None)).ConfigureAwait(false);
            }

            var result = await pending.ConfigureAwait(false);
            if (!result.Success)
            {
                run.Failed = true;
                var stderr = Redact(result.StandardError);
                HlsStreamingLog.RunFailed(
                    logger,
                    run.MovieId,
                    run.Key.VersionHash,
                    run.Key.AudioOrdinal,
                    result.ExitCode,
                    stderr);
            }
            else
            {
                PublishStage(run, staging);
            }
        }
        catch (OperationCanceledException)
        {
            run.Stopped = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException)
        {
            run.Failed = true;
            logger.LogWarning(
                exception,
                "HLS run failed movieId={MovieId} version={SourceVersion}",
                run.MovieId,
                run.Key.VersionHash);
        }
        finally
        {
            store.EndWriter(run.Key, run.Id);
            RemovePartials(run);
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Staging cleanup is retried by RemovePartials and idle cleanup.
            }

            ReleaseSlot(run);
            run.Completion.TrySetResult();
        }
    }

    // ffmpeg creates init.mp4 before it writes the moov box; an empty read must not become canonical.
    private bool InitReadyToPublish(HlsRun run, string init) =>
        File.Exists(init) && new FileInfo(init).Length > 0 && !File.Exists(store.InitPath(run.Key));

    private void PublishProgress(HlsRun run, string staging)
    {
        if (run.Failed || !Directory.Exists(staging))
        {
            return;
        }

        try
        {
            var init = Path.Combine(staging, "init.mp4");
            if (InitReadyToPublish(run, init))
            {
                if (!ValidateInit(run.Key, run.Id, File.ReadAllBytes(init)))
                {
                    run.Failed = true;
                    return;
                }

                store.PublishTemp(run.Key, init, store.InitPath(run.Key));
            }

            foreach (var segment in Directory.EnumerateFiles(staging, "seg-*.m4s"))
            {
                PublishStagedSegment(run, segment);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Partial ffmpeg output is retried on the next progress tick.
        }
    }

    private static int ChooseStartSegment(int segment, bool preRoll, KeyframeIndex keyframes)
    {
        var start = preRoll && segment > 0 ? segment - 1 : segment;
        while (start > 0 && keyframes.End(start) - keyframes.Start(start) < MinimumSeekGapSeconds)
        {
            start--;
        }

        return start;
    }

    private void PublishStagedSegment(HlsRun run, string stagedPath)
    {
        var name = Path.GetFileName(stagedPath);
        if (!TryParseStagedSegment(name, out var number) || number < run.PlayableStart)
        {
            return;
        }

        var finalPath = Path.Combine(store.Directory(run.Key), name);
        if (File.Exists(finalPath))
        {
            ObserveStaged(run, number);
            return;
        }

        try
        {
            store.PublishTemp(run.Key, stagedPath, finalPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        ObserveStaged(run, number);
    }

    private void ObserveStaged(HlsRun run, int number) =>
        ObserveFinalized(
            run.Key,
            run.Id,
            number,
            number < run.Keyframes.Count ? run.Keyframes.End(number) : run.FrontierEnd);

    private static bool TryParseStagedSegment(string name, out int segment)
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
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out segment);
    }

    private void PublishStage(HlsRun run, string staging)
    {
        if (!Directory.Exists(staging))
        {
            return;
        }

        var init = Path.Combine(staging, "init.mp4");
        if (InitReadyToPublish(run, init))
        {
            if (!ValidateInit(run.Key, run.Id, File.ReadAllBytes(init)))
            {
                run.Failed = true;
                return;
            }

            store.PublishTemp(run.Key, init, store.InitPath(run.Key));
        }

        foreach (var segment in Directory.EnumerateFiles(staging, "seg-*.m4s"))
        {
            PublishStagedSegment(run, segment);
        }
    }

    private void Escalate(HlsRun run)
    {
        Interlocked.Increment(ref escalations);
        run.ForcefulCancellation.Cancel();
    }

    private void NoteFrontier(HlsRun run)
    {
        lock (sync)
        {
            frontiers[run.Key] = new Frontier(
                run.FrontierSegment,
                run.FrontierEnd,
                run.Keyframes,
                run.MovieId,
                run.SourcePath);
        }
    }

    private void ReleaseSlot(HlsRun run)
    {
        if (run.ReleaseSlotOnce())
        {
            gate.Release();
        }
    }

    private void RemovePartials(HlsRun run)
    {
        var directory = store.Directory(run.Key);
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".part", StringComparison.Ordinal)
                || name.StartsWith(".stage-", StringComparison.Ordinal))
            {
                store.DeletePartial(run.Key, file);
            }
        }
    }

    private HlsRun? FindCoveringRun(HlsMediaKey key, int segment, KeyframeIndex keyframes)
    {
        lock (sync)
        {
            return active.Values.FirstOrDefault(run =>
                run.Key == key
                && !run.Completion.Task.IsCompleted
                && !run.Failed
                && run.PlayableStart <= segment
                && segment <= run.FrontierSegment + 1
                && keyframes.Start(segment) - run.FrontierEnd <= 30);
        }
    }

    private static IReadOnlyList<string> BuildArguments(HlsRun run, string sourcePath, string staging)
    {
        var ordinal = run.Key.AudioOrdinal.ToString(CultureInfo.InvariantCulture);
        var start = run.StartSegment.ToString(CultureInfo.InvariantCulture);
        var seek = run.StartSegment == 0
            ? "0"
            : (run.Keyframes.Start(run.StartSegment) + SeekMarginSeconds).ToString("0.###", CultureInfo.InvariantCulture);
        // The 0.15 s margin beats ffmpeg's 3/23 s B-frame back-off; the 10 s offset keeps
        // first-frame decode times positive so runs from any start produce identical timestamps.
        var offset = TimestampOffsetSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        return
        [
            "-nostdin",
            "-y",
            "-noaccurate_seek",
            "-ss",
            seek,
            "-i",
            sourcePath,
            "-copyts",
            "-map",
            "0:v:0",
            "-map",
            "0:a:" + ordinal,
            "-c:v",
            "copy",
            "-c:a",
            "aac",
            "-b:a",
            "192k",
            "-ac",
            "2",
            "-output_ts_offset",
            offset,
            "-f",
            "hls",
            "-hls_time",
            "0.001",
            "-hls_segment_type",
            "fmp4",
            "-hls_segment_options",
            "movflags=+frag_discont",
            "-hls_fmp4_init_filename",
            "init.mp4",
            "-hls_segment_filename",
            Path.Combine(staging, "seg-%d.m4s"),
            "-start_number",
            start,
            "-hls_flags",
            "independent_segments+temp_file",
            Path.Combine(staging, "index.m3u8"),
        ];
    }

    private static string Redact(string value)
    {
        const int Maximum = 256;
        return value.Replace('\r', ' ').Replace('\n', ' ')[..Math.Min(Maximum, value.Length)];
    }

    private sealed record Frontier(int Segment, double End, KeyframeIndex Keyframes, int MovieId, string SourcePath)
    {
        public double LastRequestedEnd { get; init; }
    }
}
