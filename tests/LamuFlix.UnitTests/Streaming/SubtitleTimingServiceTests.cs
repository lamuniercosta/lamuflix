using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Streaming;

public sealed class SubtitleTimingServiceTests
{
    [Fact]
    public async Task GetOrStart_ParallelCalls_MeasuresOnce()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = FakeProcessRunner.RespondingAsync(async (executable, arguments, token) =>
        {
            await release.Task.WaitAsync(token).ConfigureAwait(false);
            return FakeResponses.RespondSoundClear(executable, arguments);
        });
        var service = CreateService(files.Root, runner);
        await service.StartAsync(CancellationToken.None);

        // act
        var first = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        var second = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        var third = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        release.SetResult();
        var settled = await WaitForTerminalAsync(service, files);

        // assert
        first.Status.ShouldBe(SubtitleTimingStatus.Measuring);
        second.Status.ShouldBe(SubtitleTimingStatus.Measuring);
        third.Status.ShouldBe(SubtitleTimingStatus.Measuring);
        settled.Status.ShouldBe(SubtitleTimingStatus.Measured);
        settled.DelayMs.ShouldBe(-10000);
        ProbeCalls(runner).ShouldBe(1);
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task GetOrStart_StoredResult_IsReusedByNewInstanceWithoutMeasuring()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var runner = FakeProcessRunner.Responding(FakeResponses.RespondSoundClear);
        var firstService = CreateService(files.Root, runner);
        await firstService.StartAsync(CancellationToken.None);
        _ = firstService.GetOrStart(files.VideoPath, files.SubtitlePath);
        var settled = await WaitForTerminalAsync(firstService, files);
        await firstService.StopAsync(CancellationToken.None);
        firstService.Dispose();
        var secondRunner = FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure);
        var secondService = CreateService(files.Root, secondRunner);

        // act
        var reused = secondService.GetOrStart(files.VideoPath, files.SubtitlePath);

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Measured);
        reused.Status.ShouldBe(SubtitleTimingStatus.Measured);
        reused.DelayMs.ShouldBe(-10000);
        secondRunner.CallCount.ShouldBe(0);
        secondService.Dispose();
    }

    [Fact]
    public async Task GetOrStart_ChangedSubtitleFile_IsMeasuredAgain()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var runner = FakeProcessRunner.Responding(FakeResponses.RespondSoundClear);
        var service = CreateService(files.Root, runner);
        await service.StartAsync(CancellationToken.None);
        _ = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        var settled = await WaitForTerminalAsync(service, files);
        await File.AppendAllTextAsync(files.SubtitlePath, "\n", TestContext.Current.CancellationToken);

        // act
        var again = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        var remeasured = again.Status == SubtitleTimingStatus.Measured
            ? again
            : await WaitForTerminalAsync(service, files);

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Measured);
        remeasured.Status.ShouldBe(SubtitleTimingStatus.Measured);
        ProbeCalls(runner).ShouldBe(2);
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task GetOrStart_MeasurementFailure_ReturnsUnclearAndStoresNoFile()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var runner = FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure);
        var service = CreateService(files.Root, runner);
        await service.StartAsync(CancellationToken.None);
        _ = service.GetOrStart(files.VideoPath, files.SubtitlePath);

        // act
        var settled = await WaitForTerminalAsync(service, files);

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        settled.DelayMs.ShouldBe(0);
        Directory.GetFiles(Path.Combine(files.Root, "subtitle-timing")).ShouldBeEmpty();
        service.GetOrStart(files.VideoPath, files.SubtitlePath).Status.ShouldBe(SubtitleTimingStatus.Unclear);
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task GetOrStart_ProbeFailure_ReturnsUnclearStoresNoFileAndNewInstanceMeasuresAgain()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var failing = FakeProcessRunner.Responding((_, _) => new LamuFlix.Infrastructure.Thumbnails.ProcessResult(false, 1, string.Empty, "boom", "NonZeroExit"));
        var firstService = CreateService(files.Root, failing);
        await firstService.StartAsync(CancellationToken.None);
        _ = firstService.GetOrStart(files.VideoPath, files.SubtitlePath);

        // act
        var settled = await WaitForTerminalAsync(firstService, files);
        var storedAfterFailure = Directory.GetFiles(Path.Combine(files.Root, "subtitle-timing"));
        await firstService.StopAsync(CancellationToken.None);
        firstService.Dispose();
        var succeeding = FakeProcessRunner.Responding(FakeResponses.RespondSoundClear);
        var secondService = CreateService(files.Root, succeeding);
        await secondService.StartAsync(CancellationToken.None);
        _ = secondService.GetOrStart(files.VideoPath, files.SubtitlePath);
        var remeasured = await WaitForTerminalAsync(secondService, files);

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        settled.DelayMs.ShouldBe(0);
        storedAfterFailure.ShouldBeEmpty();
        remeasured.Status.ShouldBe(SubtitleTimingStatus.Measured);
        remeasured.DelayMs.ShouldBe(-10000);
        ProbeCalls(succeeding).ShouldBe(1);
        await secondService.StopAsync(CancellationToken.None);
        secondService.Dispose();
    }

    [Fact]
    public async Task GetOrStart_ShortFilm_StoresUnclearForNewInstance()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var runner = FakeProcessRunner.Responding((_, _) =>
            new LamuFlix.Infrastructure.Thumbnails.ProcessResult(true, 0, FakeResponses.ProbeJson(600, "5.1", withText: false), string.Empty, null));
        var firstService = CreateService(files.Root, runner);
        await firstService.StartAsync(CancellationToken.None);
        _ = firstService.GetOrStart(files.VideoPath, files.SubtitlePath);
        var settled = await WaitForTerminalAsync(firstService, files);
        await firstService.StopAsync(CancellationToken.None);
        firstService.Dispose();
        var secondRunner = FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure);
        var secondService = CreateService(files.Root, secondRunner);

        // act
        var reused = secondService.GetOrStart(files.VideoPath, files.SubtitlePath);

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        reused.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        Directory.GetFiles(Path.Combine(files.Root, "subtitle-timing")).ShouldNotBeEmpty();
        secondRunner.CallCount.ShouldBe(0);
        secondService.Dispose();
    }

    [Fact]
    public async Task GetOrStart_FailureMessageWithPath_LogsOnlyTheExceptionTypeName()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var logger = new CapturingLogger();
        var videoPath = files.VideoPath;
        var root = files.Root;
        var runner = FakeProcessRunner.RespondingAsync((_, _, _) =>
            throw new IOException($"Could not read '{videoPath}' from '{root}'."));
        var service = CreateService(files.Root, runner, logger);
        await service.StartAsync(CancellationToken.None);
        _ = service.GetOrStart(files.VideoPath, files.SubtitlePath);

        // act
        var settled = await WaitForTerminalAsync(service, files);
        var attempts = 0;
        while (!logger.Messages.Any(message => message.Contains("IOException", StringComparison.Ordinal)) && attempts < 200000)
        {
            await Task.Yield();
            attempts++;
        }

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        logger.Messages.ShouldContain(message => message.Contains("IOException", StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains(files.Root, StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains(files.VideoPath, StringComparison.Ordinal));
        foreach (var message in logger.Messages)
        {
            message.Contains("Could not read", StringComparison.Ordinal).ShouldBeFalse();
        }

        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task GetOrStart_StoreFailure_LogsStoreMessageWithOnlyTheExceptionTypeName()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var logger = new CapturingLogger();
        var timingRoot = Path.Combine(files.Root, "subtitle-timing");
        var runner = FakeProcessRunner.Responding((executable, arguments) =>
        {
            if (FakeResponses.IsProbe(executable, arguments) && Directory.Exists(timingRoot))
            {
                Directory.Delete(timingRoot, recursive: true);
                File.WriteAllText(timingRoot, "not a directory");
            }

            return FakeResponses.RespondSoundClear(executable, arguments);
        });
        var service = CreateService(files.Root, runner, logger);
        await service.StartAsync(CancellationToken.None);
        _ = service.GetOrStart(files.VideoPath, files.SubtitlePath);

        // act
        var settled = await WaitForTerminalAsync(service, files);
        var attempts = 0;
        while (!logger.Messages.Any(message => message.Contains("could not be stored", StringComparison.Ordinal)) && attempts < 200000)
        {
            await Task.Yield();
            attempts++;
        }

        // assert
        settled.Status.ShouldBe(SubtitleTimingStatus.Measured);
        logger.Messages.ShouldContain(message => message.Contains("could not be stored", StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains(files.Root, StringComparison.Ordinal));
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public void GetOrStart_RelativeVideoPath_ThrowsArgumentException()
    {
        // arrange
        var service = CreateService(Path.GetTempPath(), FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure));

        // act
        // ReSharper disable once AccessToDisposedClosure // the lambda runs inside Should.Throw, before the dispose
        var act = () => service.GetOrStart("movie.mkv", Path.Combine(Path.GetTempPath(), "movie.srt"));

        // assert
        Should.Throw<ArgumentException>(act).ParamName.ShouldBe("videoPath");
        service.Dispose();
    }

    [Fact]
    public void GetOrStart_RelativeSubtitlePath_ThrowsArgumentException()
    {
        // arrange
        var service = CreateService(Path.GetTempPath(), FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure));

        // act
        // ReSharper disable once AccessToDisposedClosure // the lambda runs inside Should.Throw, before the dispose
        var act = () => service.GetOrStart(Path.Combine(Path.GetTempPath(), "movie.mkv"), "movie.srt");

        // assert
        Should.Throw<ArgumentException>(act).ParamName.ShouldBe("subtitlePath");
        service.Dispose();
    }

    [Fact]
    public void GetOrStart_UncomputableKey_ReturnsUnclearAndLogsWarningWithoutPaths()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var logger = new CapturingLogger();
        var service = CreateService(files.Root, FakeProcessRunner.Responding(FakeResponses.RespondSoundFailure), logger);
        var missing = Path.Combine(files.Root, "missing.mkv");

        // act
        var state = service.GetOrStart(missing, files.SubtitlePath);

        // assert
        state.Status.ShouldBe(SubtitleTimingStatus.Unclear);
        logger.Messages.ShouldContain(message => message.Contains("version could not be computed", StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains(files.Root, StringComparison.Ordinal));
        logger.Messages.ShouldNotContain(message => message.Contains(missing, StringComparison.Ordinal));
        service.Dispose();
    }

    [Fact]
    public async Task StopAsync_WhileMeasuring_StopsTheWorker()
    {
        // arrange
        using var files = new TimingFiles(SubtitleTimingFakeData.ShiftedSubtitleText(10));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = FakeProcessRunner.RespondingAsync(async (_, _, token) =>
        {
            entered.TrySetResult();
            await never.Task.WaitAsync(token).ConfigureAwait(false);
            return FakeResponses.RespondSoundClear("ffmpeg", []);
        });
        var service = CreateService(files.Root, runner);
        await service.StartAsync(CancellationToken.None);
        _ = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        await entered.Task;

        // act
        await service.StopAsync(CancellationToken.None);

        // assert
        service.GetOrStart(files.VideoPath, files.SubtitlePath).Status.ShouldBe(SubtitleTimingStatus.Measuring);
        service.Dispose();
    }

    private static SubtitleTimingService CreateService(string root, FakeProcessRunner runner) =>
        CreateService(root, runner, NullLogger<SubtitleTimingService>.Instance);

    private static SubtitleTimingService CreateService(string root, FakeProcessRunner runner, ILogger<SubtitleTimingService> logger) =>
        new(
            Path.Combine(root, "subtitle-timing"),
            new SubtitleTimingSampler(runner, "ffmpeg"),
            logger,
            TimeProvider.System);

    private static int ProbeCalls(FakeProcessRunner runner)
    {
        var count = 0;
        foreach (var call in runner.Calls)
        {
            if (FakeResponses.HasArg(call.Arguments, "-show_entries"))
            {
                count++;
            }
        }

        return count;
    }

    private static async Task<SubtitleTimingState> WaitForTerminalAsync(SubtitleTimingService service, TimingFiles files)
    {
        var state = service.GetOrStart(files.VideoPath, files.SubtitlePath);
        var attempts = 0;
        while (state.Status == SubtitleTimingStatus.Measuring && attempts < 200000)
        {
            await Task.Yield();
            state = service.GetOrStart(files.VideoPath, files.SubtitlePath);
            attempts++;
        }

        return state;
    }

    private sealed class CapturingLogger : ILogger<SubtitleTimingService>
    {
        private readonly List<string> messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (messages)
                {
                    return [.. messages];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (exception is not null)
            {
                message = string.Concat(message, " ", exception.GetType().Name, " ", exception.Message);
            }

            lock (messages)
            {
                messages.Add(message);
            }
        }
    }

    private sealed class TimingFiles : IDisposable
    {
        public TimingFiles(string subtitleText)
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-timing-service-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            VideoPath = Path.Combine(Root, "movie.mkv");
            SubtitlePath = Path.Combine(Root, "movie.srt");
            File.WriteAllBytes(VideoPath, [1, 2, 3]);
            File.WriteAllText(SubtitlePath, subtitleText);
        }

        public string Root { get; }

        public string VideoPath { get; }

        public string SubtitlePath { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}
