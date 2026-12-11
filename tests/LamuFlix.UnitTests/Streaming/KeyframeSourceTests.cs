// ReSharper disable NullableWarningSuppressionIsUsed, AccessToModifiedClosure, MethodHasAsyncOverload, UseAwaitUsing, RedundantArgumentDefaultValue, RedundantAssignment, RedundantSuppressNullableWarningExpression, UnusedParameter.Local
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;

namespace LamuFlix.UnitTests.Streaming;

public sealed class KeyframeSourceTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TryParse_ValidFfprobeJson_ReadsKeyframesAndDuration()
    {
        // arrange
        const string json = """
            {"frames":[{"best_effort_timestamp_time":"0.000000"},{"best_effort_timestamp_time":"2.000000"},{"best_effort_timestamp_time":"4.000000"}],"format":{"duration":"6.000000"}}
            """;

        // act
        var parsed = KeyframeScanParser.TryParse(json, out var index);

        // assert
        parsed.ShouldBeTrue();
        index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
        index.Duration.ShouldBe(6, tolerance: 0.000001);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("{\"frames\":[{\"best_effort_timestamp_time\":\"abc\"}],\"format\":{\"duration\":\"6\"}}")]
    [InlineData("{\"frames\":[],\"format\":{}}")]
    public void TryParse_MalformedFfprobeOutput_Fails(string json)
    {
        // act
        var parsed = KeyframeScanParser.TryParse(json, out var index);

        // assert
        parsed.ShouldBeFalse();
        index.ShouldBeNull();
    }

    [Fact]
    public void TryParse_LargeValidScanAbove64KiB_ReadsAllKeyframes()
    {
        // arrange
        var json = BuildScanJson(frameCount: 5000, stepSeconds: 2);

        // act
        var parsed = KeyframeScanParser.TryParse(json, out var index);

        // assert
        json.Length.ShouldBeGreaterThan(64 * 1024);
        parsed.ShouldBeTrue();
        index!.Keyframes.Count.ShouldBe(5000);
        index.Keyframes[0].ShouldBe(0, tolerance: 0.000001);
        index.Keyframes[^1].ShouldBe(9998, tolerance: 0.000001);
        index.Duration.ShouldBe(10000, tolerance: 0.000001);
    }

    [Fact]
    public void TryParse_OutputAboveScanCap_Fails()
    {
        // arrange
        var json = new string('x', (16 * 1024 * 1024) + 1);

        // act
        var parsed = KeyframeScanParser.TryParse(json, out var index);

        // assert
        parsed.ShouldBeFalse();
        index.ShouldBeNull();
    }

    [Fact]
    public async Task TryGetAsync_ScanOutputAbove64KiB_ReadsIndexAndWritesSidecar()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var scanJson = BuildScanJson(frameCount: 2000, stepSeconds: 2);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(new ProcessResult(true, 0, scanJson, string.Empty, null)),
        };
        var keyframes = new KeyframeSource(
            root.Path,
            runner,
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            new FakeConcurrencyGate(2),
            "ffprobe",
            TimeSpan.FromMinutes(5));
        var hash = SourceVersionIdentity.FromFile(source);

        // act
        var index = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        scanJson.Length.ShouldBeGreaterThan(64 * 1024);
        index.ShouldNotBeNull();
        index!.Keyframes.Count.ShouldBe(2000);
        index.Duration.ShouldBe(4000, tolerance: 0.000001);
        runner.Snapshot().Count.ShouldBe(1);
        File.Exists(keyframes.SidecarPath(hash)).ShouldBeTrue();
    }

    [Fact]
    public async Task TryGetAsync_WithoutUsableCues_RunsOneScanAndWritesSidecar()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(new ProcessResult(
                true,
                0,
                "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"},{\"best_effort_timestamp_time\":\"2\"},{\"best_effort_timestamp_time\":\"4\"}],\"format\":{\"duration\":\"6\"}}",
                string.Empty,
                null)),
        };
        var gate = new FakeConcurrencyGate(2);
        var clock = new ManualTimeProvider(StartedAt);
        var keyframes = new KeyframeSource(root.Path, runner, new HlsRecordingLogger(), clock, gate, "ffprobe", TimeSpan.FromMinutes(5));
        var hash = SourceVersionIdentity.FromFile(source);

        // act
        var index = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        index.ShouldNotBeNull();
        index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
        runner.Snapshot().Count.ShouldBe(1);
        runner.Snapshot()[0].Arguments.ShouldContain("-skip_frame");
        runner.Snapshot()[0].Arguments.ShouldContain("nokey");
        File.Exists(keyframes.SidecarPath(hash)).ShouldBeTrue();
        gate.Active.ShouldBe(0);
        index = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        runner.Snapshot().Count.ShouldBe(1);
    }

    [Fact]
    public async Task TryGetAsync_AfterSourceChange_IgnoresOldSidecar()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var oldHash = SourceVersionIdentity.FromFile(source);
        var runner = new HlsScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(new ProcessResult(
                true,
                0,
                "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"},{\"best_effort_timestamp_time\":\"2\"}],\"format\":{\"duration\":\"4\"}}",
                string.Empty,
                null)),
        };
        var keyframes = new KeyframeSource(
            root.Path,
            runner,
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            new FakeConcurrencyGate(2),
            "ffprobe", TimeSpan.FromMinutes(5));
        await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        File.WriteAllText(source, "changed");
        File.SetLastWriteTimeUtc(source, StartedAt.UtcDateTime.AddMinutes(1));
        var newHash = SourceVersionIdentity.FromFile(source);

        // act
        var index = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        newHash.ShouldNotBe(oldHash);
        runner.Snapshot().Count.ShouldBe(2);
        index!.Keyframes.Count.ShouldBe(2);
        keyframes.Cached(oldHash).ShouldBeNull();
    }

    [Fact]
    public async Task TryGetAsync_SharedScanWaitersCancelIndependently()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = 0;
        var runner = new HlsScriptedRunner
        {
            Responder = async (_, token) =>
            {
                using var registration = token.Register(() => Interlocked.Increment(ref cancelled));
                entered.TrySetResult();
                await release.Task;
                return new ProcessResult(
                    true,
                    0,
                    "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"},{\"best_effort_timestamp_time\":\"2\"}],\"format\":{\"duration\":\"4\"}}",
                    string.Empty,
                    null);
            },
        };
        var gate = new FakeConcurrencyGate(2);
        var keyframes = new KeyframeSource(
            root.Path,
            runner,
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            gate,
            "ffprobe", TimeSpan.FromMinutes(5));
        using var firstCancellation = new CancellationTokenSource();
        using var secondCancellation = new CancellationTokenSource();
        var first = keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), firstCancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var second = keyframes.TryGetAsync(43, source, TimeSpan.FromSeconds(10), secondCancellation.Token);

        // act
        firstCancellation.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(async () => await first);
        release.TrySetResult();
        var shared = await second;
        await entered.Task;

        // assert
        shared.ShouldNotBeNull();
        runner.Snapshot().Count.ShouldBe(1);
        gate.Active.ShouldBe(0);
        Volatile.Read(ref cancelled).ShouldBe(0);
    }

    [Fact]
    public async Task TryGetAsync_WhenScanExceedsWait_ReturnsNullWithoutReleasingSharedSlot()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new HlsScriptedRunner
        {
            Responder = async (_, _) =>
            {
                await release.Task;
                return new ProcessResult(
                    true,
                    0,
                    "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"}],\"format\":{\"duration\":\"2\"}}",
                    string.Empty,
                    null);
            },
        };
        var gate = new FakeConcurrencyGate(2);
        var clock = new ManualTimeProvider(StartedAt);
        var keyframes = new KeyframeSource(root.Path, runner, new HlsRecordingLogger(), clock, gate, "ffprobe", TimeSpan.FromMinutes(5));
        var pending = keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await clock.WaitForPendingTimerAsync(TestContext.Current.CancellationToken);

        // act
        clock.Advance(TimeSpan.FromSeconds(11));
        var result = await pending;

        // assert
        result.ShouldBeNull();
        gate.Active.ShouldBe(1);
        release.TrySetResult();
        await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        gate.Active.ShouldBe(0);
    }

    [Fact]
    public async Task TryGetAsync_ScanFailsAfterWait_SurfacesFailureBeforeRetrying()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var runner = new HlsScriptedRunner
        {
            Responder = async (_, _) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    await release.Task;
                    return new ProcessResult(false, -1, string.Empty, string.Empty, "TimedOut");
                }

                return new ProcessResult(true, 0,
                    "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"}],\"format\":{\"duration\":\"2\"}}",
                    string.Empty, null);
            },
        };
        var gate = new FakeConcurrencyGate(2);
        var clock = new ManualTimeProvider(StartedAt);
        var timeout = TimeSpan.FromMinutes(5);
        var keyframes = new KeyframeSource(root.Path, runner, new HlsRecordingLogger(), clock, gate, "ffprobe", timeout);
        var first = keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await clock.WaitForPendingTimerAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(11));
        (await first).ShouldBeNull();
        release.SetResult();
        SpinWait.SpinUntil(() => gate.Active == 0, TimeSpan.FromSeconds(5)).ShouldBeTrue();

        // act
        var failure = await Should.ThrowAsync<HlsGenerationFailedException>(() =>
            keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldContain("TimedOut");
        runner.Snapshot().Count.ShouldBe(1);
        runner.Snapshot()[0].Timeout.ShouldBe(timeout);
        var retried = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        retried.ShouldNotBeNull();
        runner.Snapshot().Count.ShouldBe(2);
        gate.Active.ShouldBe(0);
    }

    [Fact]
    public void SidecarRoundTrip_PreservesIndexAndRejectsDifferentVersion()
    {
        // arrange
        using var root = new HlsTempRoot();
        var keyframes = new KeyframeSource(
            root.Path,
            new HlsScriptedRunner(),
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            new FakeConcurrencyGate(2),
            "ffprobe", TimeSpan.FromMinutes(5));
        var expected = new KeyframeIndex([0, 2, 4], 6);
        var path = keyframes.SidecarPath("version-one");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new KeyframeSidecar("version-one", expected)));

        // act
        var loaded = KeyframeSource.TryLoadSidecar(path, "version-one", out var index);
        var rejected = KeyframeSource.TryLoadSidecar(path, "version-two", out _);

        // assert
        loaded.ShouldBeTrue();
        index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
        rejected.ShouldBeFalse();
    }

    [Fact]
    public void SourceVersionIdentity_FullSha256OfStableTuple()
    {
        // arrange
        var path = Path.Combine("library", "movie.mkv");

        // act
        var first = SourceVersionIdentity.Compute(path, 1234, 4567);
        var same = SourceVersionIdentity.Compute(path, 1234, 4567);
        var changed = SourceVersionIdentity.Compute(path, 1235, 4567);

        // assert
        first.Length.ShouldBe(64);
        first.ShouldBe(same);
        first.ShouldNotBe(changed);
    }

    [Fact]
    public async Task TryGetAsync_ConcurrentDifferentVersions_ScansIndependently()
    {
        // arrange
        using var root = new HlsTempRoot();
        var first = root.WriteSource("first.mkv");
        var second = root.WriteSource("second.mkv", "other");
        var gate = new FakeConcurrencyGate(2);
        var runner = new HlsScriptedRunner
        {
            Responder = (invocation, _) =>
            {
                var duration = invocation.Arguments[^1].EndsWith("first.mkv", StringComparison.Ordinal) ? "6" : "8";
                return Task.FromResult(new ProcessResult(
                    true,
                    0,
                    "{\"frames\":[{\"best_effort_timestamp_time\":\"0\"},{\"best_effort_timestamp_time\":\"2\"},{\"best_effort_timestamp_time\":\"4\"}],\"format\":{\"duration\":\"" + duration + "\"}}",
                    string.Empty,
                    null));
            },
        };
        var keyframes = new KeyframeSource(
            root.Path,
            runner,
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            gate,
            "ffprobe", TimeSpan.FromMinutes(5));

        // act
        var pending = new[]
        {
            keyframes.TryGetAsync(42, first, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
            keyframes.TryGetAsync(43, second, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
        };
        var indexes = await Task.WhenAll(pending);

        // assert
        indexes[0]!.Duration.ShouldBe(6, tolerance: 0.000001);
        indexes[1]!.Duration.ShouldBe(8, tolerance: 0.000001);
        runner.Snapshot().Count.ShouldBe(2);
    }

    [Fact]
    public async Task TryGetAsync_UsableCues_DoesNotStartFfprobeScan()
    {
        // arrange
        using var root = new HlsTempRoot();
        var source = root.WriteSource("movie.mkv");
        var cues = HlsCuesFixture.Create(6);
        File.WriteAllBytes(source, cues);
        File.SetLastWriteTimeUtc(source, StartedAt.UtcDateTime);
        var runner = new HlsScriptedRunner();
        var keyframes = new KeyframeSource(
            root.Path,
            runner,
            new HlsRecordingLogger(),
            new ManualTimeProvider(StartedAt),
            new FakeConcurrencyGate(2),
            "ffprobe", TimeSpan.FromMinutes(5));

        // act
        var index = await keyframes.TryGetAsync(42, source, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        index!.Keyframes.ShouldBe([0, 2, 4], tolerance: 0.000001);
        runner.Snapshot().ShouldBeEmpty();
        File.Exists(keyframes.SidecarPath(SourceVersionIdentity.FromFile(source))).ShouldBeFalse();
    }

    private static string BuildScanJson(int frameCount, double stepSeconds)
    {
        var builder = new StringBuilder();
        builder.Append("{\"frames\":[");
        for (var index = 0; index < frameCount; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append("{\"best_effort_timestamp_time\":\"");
            builder.Append((index * stepSeconds).ToString("0.###", CultureInfo.InvariantCulture));
            builder.Append("\"}");
        }

        builder.Append("],\"format\":{\"duration\":\"");
        builder.Append((frameCount * stepSeconds).ToString("0.###", CultureInfo.InvariantCulture));
        builder.Append("\"}}");
        return builder.ToString();
    }
}
