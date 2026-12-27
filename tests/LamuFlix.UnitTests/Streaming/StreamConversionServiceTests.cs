using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LamuFlix.UnitTests.Streaming;

public sealed class StreamConversionServiceTests
{
    public static TheoryData<string> DirectCodecs => new()
    {
        "aac",
        "mp3",
        "opus",
        "vorbis",
        "truehd",
    };

    public static TheoryData<string, bool> MalformedProbeOutputs => new()
    {
        { "not-json", false },
        { "{}", false },
        { "{\"streams\":{}}", false },
        { "{\"streams\":[{\"codec_type\":\"audio\"}]}", false },
        { "{\"streams\":[{\"codec_type\":\"audio\",\"codec_name\":\"\"}]}", false },
    };

    [Fact]
    public async Task GetHlsPlaylistAsync_DefaultAudioTrack_MapsItsOrdinal()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteCuesSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe(("aac", false), ("ac3", false), ("dts", true)))),
        };
        var service = CreateService(temporary, runner);

        // act
        var playlist = await service.GetHlsPlaylistAsync(42, source, TestContext.Current.CancellationToken);

        // assert
        playlist.AudioOrdinal.ShouldBe(2);
        var probe = runner.Snapshot().Single();
        probe.Executable.ShouldBe("ffprobe");
        probe.Arguments.ShouldContain("stream=codec_type,codec_name,disposition=default");
        probe.Timeout.ShouldBe(TimeSpan.FromSeconds(30));
        runner.Snapshot().ShouldNotContain(invocation => invocation.Executable == "ffmpeg");
    }

    [Fact]
    public async Task GetHlsPlaylistAsync_WithoutDefaultAudio_SelectsFirstAudioInInputOrder()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteCuesSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe(("ac3", false), ("eac3", false)))),
        };
        var service = CreateService(temporary, runner);

        // act
        var playlist = await service.GetHlsPlaylistAsync(43, source, TestContext.Current.CancellationToken);

        // assert
        playlist.AudioOrdinal.ShouldBe(0);
    }

    [Theory]
    [InlineData("ac3")]
    [InlineData("eac3")]
    [InlineData("dts")]
    public async Task NeedsHlsAsync_ConversionCodecs_ReturnsTrue(string codec)
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe((codec, true)))),
        };
        var service = CreateService(temporary, runner);

        // act
        var hls = await service.NeedsHlsAsync(44, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(DirectCodecs))]
    public async Task NeedsHlsAsync_DirectCodecs_ReturnsFalse(string codec)
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe((codec, true)))),
        };
        var service = CreateService(temporary, runner);

        // act
        var hls = await service.NeedsHlsAsync(45, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeFalse();
        runner.Snapshot().ShouldNotContain(invocation => invocation.Executable == "ffmpeg");
    }

    [Fact]
    public async Task NeedsHlsAsync_SuccessfulProbeWithoutAudio_StaysDirectWithoutWarning()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(
                "{\"streams\":[{\"codec_type\":\"video\",\"codec_name\":\"hevc\"}]}")),
        };
        var logger = new RecordingLogger();
        var service = CreateService(temporary, runner, logger);

        // act
        var hls = await service.NeedsHlsAsync(46, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeFalse();
        logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task NeedsHlsAsync_ProbeFailure_WarnsWithMovieIdAndReturnsFalse()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(new ProcessResult(
                false,
                1,
                string.Empty,
                "probe error",
                "NonZeroExit")),
        };
        var logger = new RecordingLogger();
        var service = CreateService(temporary, runner, logger);

        // act
        var hls = await service.NeedsHlsAsync(47, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeFalse();
        logger.Entries.ShouldContain(entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("47", StringComparison.Ordinal)
            && entry.Message.Contains("probe-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NeedsHlsAsync_ProbeCancellation_PropagatesWithoutWarning()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, token) => throw new OperationCanceledException(token),
        };
        var logger = new RecordingLogger();
        var service = CreateService(temporary, runner, logger);

        // act
        var exception = await Should.ThrowAsync<OperationCanceledException>(
            () => service.NeedsHlsAsync(48, source, TestContext.Current.CancellationToken));

        // assert
        exception.ShouldNotBeNull();
        logger.Entries.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(MalformedProbeOutputs))]
    public async Task NeedsHlsAsync_MalformedProbeOutput_WarnsAndReturnsFalse(string json, bool unused)
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(json)),
        };
        var logger = new RecordingLogger();
        var service = CreateService(temporary, runner, logger);

        // act
        var hls = await service.NeedsHlsAsync(49, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeFalse();
        logger.Entries.ShouldContain(entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("probe-failed", StringComparison.Ordinal));
        _ = unused;
    }

    [Fact]
    public async Task NeedsHlsAsync_OversizedProbeOutput_WarnsAndReturnsFalse()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(new string('x', 70 * 1024))),
        };
        var logger = new RecordingLogger();
        var service = CreateService(temporary, runner, logger);

        // act
        var hls = await service.NeedsHlsAsync(50, source, TestContext.Current.CancellationToken);

        // assert
        hls.ShouldBeFalse();
        logger.Entries.ShouldContain(entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("probe-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NeedsHlsAsync_ReusesCachedProbeForSameSourceVersion()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe(("ac3", true)))),
        };
        var service = CreateService(temporary, runner);

        // act
        await service.NeedsHlsAsync(51, source, TestContext.Current.CancellationToken);
        await service.NeedsHlsAsync(51, source, TestContext.Current.CancellationToken);

        // assert
        runner.Snapshot().Count(invocation => invocation.Executable == "ffprobe").ShouldBe(1);
    }

    [Fact]
    public async Task NeedsHlsAsync_ReprobesAfterSourceVersionChanges()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var source = temporary.WriteSource("movie.mkv");
        var runner = new ScriptedRunner
        {
            Responder = (_, _) => Task.FromResult(Succeeded(Probe(("ac3", true)))),
        };
        var service = CreateService(temporary, runner);

        // act
        await service.NeedsHlsAsync(52, source, TestContext.Current.CancellationToken);
        TemporaryDirectory.Mutate(source, "new-version");
        await service.NeedsHlsAsync(52, source, TestContext.Current.CancellationToken);

        // assert
        runner.Snapshot().Count(invocation => invocation.Executable == "ffprobe").ShouldBe(2);
    }

    [Fact]
    public async Task CleanupAsync_LockedOldestSidecar_FinishesAndDeletesTheNextOne()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var runner = new ScriptedRunner();
        var store = new HlsSegmentStore(Path.Combine(temporary.Path, "scratch"), TimeProvider.System);
        var service = CreateService(temporary, runner, scratchSizeLimitBytes: 1);
        var older = Path.Combine(store.SidecarRoot, "older.json");
        var newer = Path.Combine(store.SidecarRoot, "newer.json");
        await File.WriteAllTextAsync(older, "{}", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 1, 1, 0, 0, 1, DateTimeKind.Utc));
        await File.WriteAllTextAsync(newer, "{}", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 1, 1, 0, 0, 2, DateTimeKind.Utc));
        await using var locked = new FileStream(older, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // act
        var cleanup = Task.Run(
            () => service.CleanupAsync(TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken);
        await cleanup.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // assert
        File.Exists(newer).ShouldBeFalse();
    }

    [Fact]
    public void Port_AfterWholeFileRemoval_ExposesOnlyHlsOperations()
    {
        // arrange
        var port = typeof(IStreamConversionService);

        // act
        var names = port.GetMethods().Select(method => method.Name).ToArray();
        var assembly = port.Assembly;

        // assert
        names.ShouldBe(["NeedsHlsAsync", "GetHlsPlaylistAsync", "OpenHlsMediaAsync", "CleanupAsync"], ignoreOrder: true);
        assembly.GetType("LamuFlix.Core.Ports.StreamConversionResult").ShouldBeNull();
        assembly.GetType("LamuFlix.Core.Ports.StreamReaderLease").ShouldBeNull();
        assembly.GetType("LamuFlix.Core.Ports.HlsMediaLease").ShouldNotBeNull();
    }

    private static StreamConversionService CreateService(
        TemporaryDirectory temporary,
        ScriptedRunner runner,
        RecordingLogger? logger = null,
        long? scratchSizeLimitBytes = null)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(temporary.Path);
        return new StreamConversionService(
            Microsoft.Extensions.Options.Options.Create(new StreamConversionOptions
            {
                ScratchDirectory = Path.Combine(temporary.Path, "scratch"),
                ScratchSizeLimitBytes = scratchSizeLimitBytes ?? new StreamConversionOptions().ScratchSizeLimitBytes,
            }),
            Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions
            {
                FfmpegPath = "ffmpeg",
                ProcessTimeoutSeconds = 30,
            }),
            runner,
            environment,
            logger ?? new RecordingLogger());
    }

    private static string Probe(params (string Codec, bool Default)[] tracks)
    {
        var entries = tracks.Select(track =>
            "{\"codec_type\":\"audio\",\"codec_name\":\"" + track.Codec
            + "\",\"disposition\":{\"default\":" + (track.Default ? 1 : 0) + "}}");
        return "{\"streams\":[" + string.Join(",", entries) + "]}";
    }

    private static ProcessResult Succeeded(string standardOutput = "") =>
        new(true, 0, standardOutput, string.Empty, null);

    private sealed record Invocation(
        string Executable,
        IReadOnlyList<string> Arguments,
        TimeSpan Timeout);

    private sealed class ScriptedRunner : IProcessRunner
    {
        private readonly Lock gate = new();

        private readonly List<Invocation> invocations = [];

        public Func<Invocation, CancellationToken, Task<ProcessResult>> Responder { get; set; } =
            (_, _) => Task.FromResult(new ProcessResult(false, null, string.Empty, string.Empty, "NonZeroExit"));

        public Task<ProcessResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken = default,
            string? workingDirectory = null)
        {
            var invocation = new Invocation(executable, [.. arguments], timeout);
            lock (gate)
            {
                invocations.Add(invocation);
            }

            return Responder(invocation, cancellationToken);
        }

        public IReadOnlyList<Invocation> Snapshot()
        {
            lock (gate)
            {
                return [.. invocations];
            }
        }
    }

    private sealed record LogEntry(LogLevel Level, string Message);

    private sealed class RecordingLogger : ILogger<StreamConversionService>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(new LogEntry(logLevel, formatter(state, exception)));
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "lamuflix-streaming-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string WriteSource(string name, string content = "source")
        {
            var path = System.IO.Path.Combine(Path, name);
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return path;
        }

        public string WriteCuesSource(string name)
        {
            var path = System.IO.Path.Combine(Path, name);
            File.WriteAllBytes(path, HlsCuesFixture.Create(30));
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return path;
        }

        public static void Mutate(string path, string content)
        {
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}
