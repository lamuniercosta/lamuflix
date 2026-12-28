// ReSharper disable NullableWarningSuppressionIsUsed, AccessToModifiedClosure, MethodHasAsyncOverload, UseAwaitUsing
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsRunSchedulerTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly HlsMediaKey Key = new(new string('a', 64), 1);
    private static readonly HlsMediaKey Other = new(new string('b', 64), 0);
    private static readonly KeyframeIndex Keyframes = new([0, 2, 4, 6, 8, 10, 12], 14);

    [Fact]
    public async Task RequestSegmentAsync_OnDiskSegment_ServesWithoutGateOrRunner()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(Key, "seg-2.m4s", [1, 2, 3]);
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));

        // act
        var path = await scheduler.RequestSegmentAsync(42, "source", Key, 2, Keyframes, CancellationToken.None);

        // assert
        path.ShouldBe(store.SegmentPath(Key, 2));
        gate.WaitCalls.ShouldBe(0);
        runner.Snapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task RequestSegmentAsync_FreeSlot_StartsContinuousRunWithPreRoll()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(new ProcessResult(true, 0, string.Empty, string.Empty, null)),
        };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));

        // act
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 3, Keyframes, CancellationToken.None);
        await Task.Delay(20, CancellationToken.None);
        store.WriteFinal(Key, "seg-3.m4s", [1]);
        await pending;

        // assert
        var invocation = runner.Snapshot().Single();
        invocation.Executable.ShouldBe("ffmpeg");
        invocation.Arguments.ShouldContain("-ss");
        invocation.Arguments[Array.IndexOf([.. invocation.Arguments], "-ss") + 1].ShouldBe("4.15");
        invocation.Arguments.ShouldContain("-copyts");
        invocation.Arguments.ShouldContain("-map");
        invocation.Arguments.ShouldContain("0:v:0");
        invocation.Arguments.ShouldContain("0:a:1");
        invocation.Arguments.ShouldContain("-c:v");
        invocation.Arguments.ShouldContain("copy");
        invocation.Arguments.ShouldContain("-c:a");
        invocation.Arguments.ShouldContain("aac");
        invocation.Arguments.ShouldContain("-f");
        invocation.Arguments.ShouldContain("hls");
        invocation.Arguments.ShouldContain("-hls_segment_type");
        invocation.Arguments.ShouldContain("fmp4");
        invocation.Arguments.ShouldNotContain("-itsoffset");
        invocation.Arguments.Count(value => value == "-i").ShouldBe(1);
        scheduler.Runs.Single().StartSegment.ShouldBe(2);
        scheduler.Runs.Single().PlayableStart.ShouldBe(3);
    }

    [Fact]
    public async Task RequestSegmentAsync_AlreadyCoveredByRun_WaitsWithoutStartingSecondRun()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner { Responder = (_, _) => release.Task };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        var runId = scheduler.StartRun(42, "source", Key, 3, Keyframes);
        scheduler.ObserveFinalized(Key, runId, 3, 4);

        // act
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 4, Keyframes, CancellationToken.None);
        await Task.Delay(20, CancellationToken.None);
        store.WriteFinal(Key, "seg-4.m4s", [1]);
        var path = await pending;
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));

        // assert
        path.ShouldBe(store.SegmentPath(Key, 4));
        runner.Snapshot().Count.ShouldBe(1);
    }

    [Fact]
    public async Task RequestSegmentAsync_GateFull_ThrowsBusyWithoutStartingProcess()
    {
        // arrange
        using var root = new HlsTempRoot();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new FakeConcurrencyGate(1);
        var runner = new HlsScriptedRunner
        {
            Responder = async (_, _) =>
            {
                await release.Task;
                return new ProcessResult(true, 0, string.Empty, string.Empty, null);
            },
        };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        scheduler.StartRun(43, "other", Other, 0, Keyframes);

        // act
        var threw = await Should.ThrowAsync<HlsBusyException>(async () =>
            await scheduler.RequestSegmentAsync(42, "source", Key, 2, Keyframes, TestContext.Current.CancellationToken));

        // assert
        threw.Message.ShouldContain("busy");
        runner.Snapshot().Count.ShouldBe(1);
        gate.Active.ShouldBe(1);
        release.TrySetResult();
    }

    [Fact]
    public async Task RequestSegmentAsync_ActiveRunTooFarAhead_StopsOldRunAndStartsNewOne()
    {
        // arrange
        using var root = new HlsTempRoot();
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => release.Task,
        };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        scheduler.StartRun(42, "source", Key, 0, Keyframes);
        var firstRun = scheduler.Runs.First();

        // act
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 6, Keyframes, CancellationToken.None);
        await Task.Delay(30, CancellationToken.None);
        store.WriteFinal(Key, "seg-6.m4s", [1]);
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await pending;

        // assert
        runner.Snapshot().Count.ShouldBe(2);
        firstRun.Stopped.ShouldBeTrue();
        scheduler.Runs.ShouldContain(run => run.Id != firstRun.Id && !run.Stopped);
        gate.Active.ShouldBeLessThanOrEqualTo(2);
    }

    [Fact]
    public async Task CheckStopRules_AfterSilence_StopsRunAndReleasesSlot()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner { Responder = (_, _) => release.Task };
        var store = new HlsSegmentStore(root.Path, clock);
        var scheduler = CreateScheduler(gate, runner, store, clock);
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);
        var run = scheduler.Runs.Single(value => value.Id == runId);
        clock.Advance(TimeSpan.FromSeconds(16));

        // act
        scheduler.CheckStopRules();
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await run.Completion.Task.WaitAsync(TestContext.Current.CancellationToken);

        // assert
        run.Stopped.ShouldBeTrue();
        gate.Active.ShouldBe(0);
    }

    [Fact]
    public async Task CheckStopRules_WhenRequestWithinHundredTwentySeconds_RestartsAtFrontier()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, clock);
        var scheduler = CreateScheduler(gate, runner, store, clock);
        var runId = scheduler.StartRun(42, "source", Key, 0, Keyframes);
        for (var finalized = 0; finalized <= 3; finalized++)
        {
            scheduler.ObserveFinalized(Key, runId, finalized, Keyframes.Start(finalized));
        }

        await scheduler.StopRunAsync(Key, runId, "completed");
        var before = runner.Snapshot().Count;

        // act
        scheduler.NoteRequest(Key, 5, Keyframes, 42, "source");
        scheduler.CheckStopRules();

        // assert
        var restarted = scheduler.Runs.Last();
        restarted.StartSegment.ShouldBe(3);
        restarted.MovieId.ShouldBe(42);
        restarted.SourcePath.ShouldBe("source");
        var restartArguments = runner.Snapshot()[before].Arguments;
        restartArguments[Array.IndexOf([.. restartArguments], "-ss") + 1].ShouldBe("6.15");
    }

    [Fact]
    public void ObserveFinalized_StaleProgressCannotAdvanceFrontier()
    {
        // arrange
        using var root = new HlsTempRoot();
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);

        // act
        scheduler.ObserveFinalized(Key, runId, 6, 8);
        var advanced = scheduler.GetFrontier(Key);
        scheduler.ObserveFinalized(Key, Guid.NewGuid(), 6, 8);
        var afterStale = scheduler.GetFrontier(Key);

        // assert
        advanced.ShouldBe(4);
        afterStale.ShouldBe(4);
    }

    [Fact]
    public void ValidateInit_SameSourceUsesCanonicalInitAndRejectsMismatch()
    {
        // arrange
        using var root = new HlsTempRoot();
        var scheduler = CreateScheduler(
            new FakeConcurrencyGate(2),
            new HlsScriptedRunner(),
            new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt)),
            new ManualTimeProvider(StartedAt));
        var runId = scheduler.StartRun(42, "source", Key, 0, Keyframes);
        var canonical = new byte[] { 1, 2, 3 };

        // act
        var accepted = scheduler.ValidateInit(Key, runId, canonical);
        var rejected = scheduler.ValidateInit(Key, Guid.NewGuid(), [9, 9, 9]);

        // assert
        accepted.ShouldBeTrue();
        rejected.ShouldBeFalse();
    }

    [Fact]
    public void ValidateInit_EmptyCandidateNeverBecomesCanonical()
    {
        // arrange
        using var root = new HlsTempRoot();
        var scheduler = CreateScheduler(
            new FakeConcurrencyGate(2),
            new HlsScriptedRunner(),
            new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt)),
            new ManualTimeProvider(StartedAt));
        var runId = scheduler.StartRun(42, "source", Key, 0, Keyframes);

        // act
        var emptyFirst = scheduler.ValidateInit(Key, runId, []);
        var realInit = scheduler.ValidateInit(Key, runId, [1, 2, 3]);

        // assert
        emptyFirst.ShouldBeFalse();
        realInit.ShouldBeTrue();
    }

    [Fact]
    public async Task StopRunAsync_EscalatesThenReleasesSlotOnlyAfterObservedExit()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner { Responder = (_, _) => release.Task };
        var store = new HlsSegmentStore(root.Path, clock);
        var scheduler = CreateScheduler(gate, runner, store, clock);
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);
        var run = scheduler.Runs.Single(value => value.Id == runId);
        var temp = store.TempPath(Key, "seg-2.m4s.part");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllBytes(temp, [1]);

        // act
        var stopping = scheduler.StopRunAsync(Key, runId, "leave");
        await clock.WaitForPendingTimerAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(3));
        var escalated = run.ForcefulCancellation.IsCancellationRequested;
        gate.Active.ShouldBe(1);
        File.Exists(temp).ShouldBeTrue();
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await stopping;

        // assert
        escalated.ShouldBeTrue();
        scheduler.Escalations.ShouldBe(1);
        gate.Active.ShouldBe(0);
        File.Exists(temp).ShouldBeFalse();
    }

    [Fact]
    public async Task FailedRun_DependentsGetGenerationFailurePartialsClearedAndRetryAllowed()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var fail = true;
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(fail
                ? new ProcessResult(false, 1, string.Empty, "boom", "NonZeroExit")
                : new ProcessResult(true, 0, string.Empty, string.Empty, null)),
        };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        var temp = store.TempPath(Key, "seg-2.m4s.part");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllBytes(temp, [1]);

        // act
        var first = await Should.ThrowAsync<HlsGenerationFailedException>(async () =>
            await scheduler.RequestSegmentAsync(42, "source", Key, 2, Keyframes, TestContext.Current.CancellationToken));
        fail = false;
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 2, Keyframes, CancellationToken.None);
        await Task.Delay(20, CancellationToken.None);
        store.WriteFinal(Key, "seg-2.m4s", [1]);
        var retry = await pending;

        // assert
        first.Message.ShouldContain("generation");
        File.Exists(temp).ShouldBeFalse();
        retry.ShouldBe(store.SegmentPath(Key, 2));
        runner.Snapshot().Count.ShouldBe(2);
        gate.Active.ShouldBe(0);
    }

    [Fact]
    public async Task RequestSegmentAsync_ListedButMissingSegment_RegeneratesInsteadOf404()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(Key, "seg-0.m4s", [1]);
        var runner = new HlsScriptedRunner();
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));

        // act
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 1, Keyframes, CancellationToken.None);
        await Task.Delay(20, CancellationToken.None);
        store.WriteFinal(Key, "seg-1.m4s", [2]);
        var path = await pending;

        // assert
        path.ShouldBe(store.SegmentPath(Key, 1));
        runner.Snapshot().ShouldNotBeEmpty();
    }

    [Fact]
    public void RapidAlternatingSeeks_TwoSlots_NoDebounceAndNoExtraSlot()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        var positions = new[] { 1, 5, 1, 6, 2, 6 };

        // act
        foreach (var position in positions)
        {
            scheduler.NoteRequest(Key, position, Keyframes);
            scheduler.CheckStopRules();
        }

        // assert
        gate.Active.ShouldBeLessThanOrEqualTo(2);
        runner.Snapshot().Count(value => value.Arguments.Contains("-ss")).ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task RequestSegmentAsync_WaitExceedsTwentySeconds_ThrowsBusy()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner { Responder = (_, _) => release.Task };
        var store = new HlsSegmentStore(root.Path, clock);
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, clock);
        var pending = scheduler.RequestSegmentAsync(42, "source", Key, 2, Keyframes, CancellationToken.None);
        await clock.WaitForPendingTimerAsync(TestContext.Current.CancellationToken);

        // act
        clock.Advance(TimeSpan.FromSeconds(21));
        var threw = await Should.ThrowAsync<HlsBusyException>(async () => await pending);

        // assert
        threw.Message.ShouldContain("busy");
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
    }

    [Fact]
    public void FurthestAheadActiveKey_SelectsRunWithGreatestDistancePastFrontier()
    {
        // arrange
        using var root = new HlsTempRoot();
        var runner = new HlsScriptedRunner { Responder = (_, _) => new TaskCompletionSource<ProcessResult>().Task };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));
        var ahead = scheduler.StartRun(42, "near", Key, 0, Keyframes);
        scheduler.StartRun(43, "far", Other, 0, Keyframes);
        for (var finalized = 0; finalized <= 2; finalized++)
        {
            scheduler.ObserveFinalized(Key, ahead, finalized, Keyframes.End(finalized));
        }

        scheduler.NoteRequest(Key, 1, Keyframes);
        scheduler.NoteRequest(Other, 5, Keyframes);

        // act
        var victim = scheduler.FurthestAheadActiveKey();

        // assert
        victim.ShouldBe(Key);
        scheduler.TrimBeyond(victim!.Value, keepThrough: 6);
    }

    [Fact]
    public async Task RunProcessAsync_PublishesEarlySegmentsWhileRunIsStillActive()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) =>
            {
                var stage = Directory.GetDirectories(store.Directory(Key), ".stage-*").Single();
                File.WriteAllBytes(Path.Combine(stage, "init.mp4"), [1, 2]);
                File.WriteAllBytes(Path.Combine(stage, "seg-2.m4s"), [3, 4]);
                return release.Task;
            },
        };
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        scheduler.StartRun(42, "source", Key, 2, Keyframes);

        // act
        var published = string.Empty;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (File.Exists(store.SegmentPath(Key, 2)))
            {
                published = store.SegmentPath(Key, 2);
                break;
            }

            await Task.Delay(20, CancellationToken.None);
        }

        // assert
        published.ShouldBe(store.SegmentPath(Key, 2));
        File.Exists(store.InitPath(Key)).ShouldBeTrue();
        scheduler.GetFrontier(Key).ShouldBe(Keyframes.End(2));
        scheduler.Runs.ShouldContain(run => !run.Completion.Task.IsCompleted);
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        for (var attempt = 0; attempt < 100 && gate.Active != 0; attempt++)
        {
            await Task.Delay(20, CancellationToken.None);
        }

        gate.Active.ShouldBe(0);
    }

    [Fact]
    public async Task StopRunAsync_DelayedExit_RetainsSlotUntilExitIsObserved()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner
        {
            Responder = async (_, _) =>
            {
                await Task.Delay(2000, CancellationToken.None);
                return new ProcessResult(true, 0, string.Empty, string.Empty, null);
            },
        };
        var store = new HlsSegmentStore(root.Path, clock);
        var scheduler = CreateScheduler(gate, runner, store, clock);
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);

        // act
        var stopping = scheduler.StopRunAsync(Key, runId, "leave");
        await Task.Delay(100, CancellationToken.None);
        var heldWhileExiting = gate.Active;
        await stopping;

        // assert
        heldWhileExiting.ShouldBe(1);
        gate.Active.ShouldBe(0);
        scheduler.Runs.Single(run => run.Id == runId).Stopped.ShouldBeTrue();
    }

    [Fact]
    public void StartRun_AlignedArguments_ContainStableTimestampAndSeekFlags()
    {
        // arrange
        using var root = new HlsTempRoot();
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));

        // act
        scheduler.StartRun(42, "source", Key, 3, Keyframes);

        // assert
        var arguments = runner.Snapshot().Single().Arguments;
        var quiet = Array.IndexOf([.. arguments], "-noaccurate_seek");
        var input = Array.IndexOf([.. arguments], "-i");
        arguments[Array.IndexOf([.. arguments], "-ss") + 1].ShouldBe("4.15");
        arguments[Array.IndexOf([.. arguments], "-output_ts_offset") + 1].ShouldBe("10");
        arguments[Array.IndexOf([.. arguments], "-hls_time") + 1].ShouldBe("0.001");
        arguments[Array.IndexOf([.. arguments], "-hls_segment_options") + 1].ShouldBe("movflags=+frag_discont");
        arguments[Array.IndexOf([.. arguments], "-hls_flags") + 1].ShouldBe("independent_segments+temp_file");
        arguments[Array.IndexOf([.. arguments], "-b:a") + 1].ShouldBe("192k");
        arguments[Array.IndexOf([.. arguments], "-ac") + 1].ShouldBe("2");
        quiet.ShouldBeGreaterThanOrEqualTo(0);
        quiet.ShouldBeLessThan(input);
    }

    [Fact]
    public void StartRun_SegmentZero_UsesZeroSeek()
    {
        // arrange
        using var root = new HlsTempRoot();
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));

        // act
        scheduler.StartRun(42, "source", Key, 0, Keyframes);

        // assert
        var arguments = runner.Snapshot().Single().Arguments;
        arguments[Array.IndexOf([.. arguments], "-ss") + 1].ShouldBe("0");
    }

    [Fact]
    public void StartRun_TightKeyframes_StepsBackToMinimumSeekGap()
    {
        // arrange
        using var root = new HlsTempRoot();
        var runner = new HlsScriptedRunner();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));
        var tight = new KeyframeIndex([0, 2, 4, 4.1, 4.2, 6], 7);

        // act
        scheduler.StartRun(42, "source", Key, 4, tight);

        // assert
        var run = scheduler.Runs.Single();
        run.PlayableStart.ShouldBe(4);
        run.StartSegment.ShouldBe(1);
        (tight.End(run.StartSegment) - tight.Start(run.StartSegment)).ShouldBeGreaterThanOrEqualTo(0.2);
    }

    [Fact]
    public async Task RunProcessAsync_StagedBelowPlayableStart_IsNotPublished()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) =>
            {
                var stage = Directory.GetDirectories(store.Directory(Key), ".stage-*").Single();
                File.WriteAllBytes(Path.Combine(stage, "init.mp4"), [1, 2]);
                File.WriteAllBytes(Path.Combine(stage, "seg-2.m4s"), [3]);
                File.WriteAllBytes(Path.Combine(stage, "seg-4.m4s"), [4]);
                return release.Task;
            },
        };
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));
        var tight = new KeyframeIndex([0, 2, 4, 4.1, 4.2, 6], 7);

        // act
        var runId = scheduler.StartRun(42, "source", Key, 4, tight);
        var run = scheduler.Runs.Single(value => value.Id == runId);
        for (var attempt = 0; attempt < 100 && !File.Exists(store.SegmentPath(Key, 4)); attempt++)
        {
            await Task.Delay(20, CancellationToken.None);
        }

        // assert
        run.PlayableStart.ShouldBe(4);
        File.Exists(store.SegmentPath(Key, 4)).ShouldBeTrue();
        File.Exists(store.SegmentPath(Key, 2)).ShouldBeFalse();
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await run.Completion.Task.WaitAsync(TestContext.Current.CancellationToken);
        File.Exists(store.SegmentPath(Key, 2)).ShouldBeFalse();
    }

    [Fact]
    public async Task RunProcessAsync_ExistingFinalSegment_ObservedWithoutOverwrite()
    {
        // arrange
        using var root = new HlsTempRoot();
        var gate = new FakeConcurrencyGate(2);
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(Key, "seg-2.m4s", [9, 9]);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) =>
            {
                var stage = Directory.GetDirectories(store.Directory(Key), ".stage-*").Single();
                File.WriteAllBytes(Path.Combine(stage, "init.mp4"), [1, 2]);
                File.WriteAllBytes(Path.Combine(stage, "seg-2.m4s"), [1]);
                File.WriteAllBytes(Path.Combine(stage, "seg-3.m4s"), [2]);
                File.WriteAllBytes(Path.Combine(stage, "seg-4.m4s"), [3]);
                return release.Task;
            },
        };
        var scheduler = CreateScheduler(gate, runner, store, new ManualTimeProvider(StartedAt));

        // act
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);
        var run = scheduler.Runs.Single(value => value.Id == runId);
        for (var attempt = 0; attempt < 100 && scheduler.GetFrontier(Key) < Keyframes.End(4); attempt++)
        {
            await Task.Delay(20, CancellationToken.None);
        }

        // assert
        scheduler.GetFrontier(Key).ShouldBe(Keyframes.End(4));
        run.FrontierSegment.ShouldBe(4);
        File.ReadAllBytes(store.SegmentPath(Key, 2)).ShouldBe([9, 9]);
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await run.Completion.Task.WaitAsync(TestContext.Current.CancellationToken);
        File.ReadAllBytes(store.SegmentPath(Key, 2)).ShouldBe([9, 9]);
    }

    [Fact]
    public async Task StartRun_ProcessExits_ReleasesTheLinkedCancellationSource()
    {
        // arrange
        using var root = new HlsTempRoot();
        var release = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var captured = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, token) =>
            {
                captured.TrySetResult(token);
                return release.Task;
            },
        };
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var scheduler = CreateScheduler(new FakeConcurrencyGate(2), runner, store, new ManualTimeProvider(StartedAt));

        // act
        var runId = scheduler.StartRun(42, "source", Key, 2, Keyframes);
        var run = scheduler.Runs.Single(value => value.Id == runId);
        var runnerToken = await captured.Task.WaitAsync(TestContext.Current.CancellationToken);
        release.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
        await run.Completion.Task.WaitAsync(TestContext.Current.CancellationToken);

        // assert
        Should.Throw<ObjectDisposedException>(() => _ = runnerToken.WaitHandle);
    }

    private static HlsRunScheduler CreateScheduler(
        FakeConcurrencyGate gate,
        HlsScriptedRunner runner,
        HlsSegmentStore store,
        ManualTimeProvider clock) =>
        new(gate, runner, store, clock, new HlsRecordingLogger(), "ffmpeg");
}
