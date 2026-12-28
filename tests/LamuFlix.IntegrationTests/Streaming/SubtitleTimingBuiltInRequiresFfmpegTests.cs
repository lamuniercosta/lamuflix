using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests.Streaming;

public sealed class SubtitleTimingBuiltInRequiresFfmpegTests
{
    private const long ShiftMs = 8000;
    private const int FilmSeconds = 1920;

    [Fact]
    [Trait("Category", "RequiresFfmpeg")]
    public async Task GetOrStart_RealFilmWithForcedFirstTrack_MeasuresBuiltInMinusEightSeconds()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var runner = new SystemProcessRunner();
        var cues = SpeechCues();
        var videoPath = Path.Combine(temporary.Path, "film.mkv");
        var subtitlePath = Path.Combine(temporary.Path, "film.srt");
        await BuildFilmAsync(runner, temporary.Path, videoPath, cues, TestContext.Current.CancellationToken);
        WriteSrt(subtitlePath, cues, ShiftMs, "external");
        var logger = new CapturingLogger();
        var service = CreateService(temporary.Path, runner, logger);
        await service.StartAsync(TestContext.Current.CancellationToken);

        // act
        var state = await WaitForTerminalAsync(service, videoPath, subtitlePath);
        await service.StopAsync(TestContext.Current.CancellationToken);
        service.Dispose();

        // assert
        state.Status.ShouldBe(SubtitleTimingStatus.Measured);
        state.DelayMs.ShouldBeInRange(-8100, -7900);
        var finished = logger.FinishedEntry.ShouldNotBeNull();
        finished.ShouldBe("BuiltInSubtitle");
    }

    private static async Task<SubtitleTimingState> WaitForTerminalAsync(
        SubtitleTimingService service,
        string videoPath,
        string subtitlePath)
    {
        var state = service.GetOrStart(videoPath, subtitlePath);
        var attempts = 0;
        while (state.Status == SubtitleTimingStatus.Measuring && attempts < 720)
        {
            attempts++;
            await Task.Delay(250, TestContext.Current.CancellationToken);
            state = service.GetOrStart(videoPath, subtitlePath);
        }

        return state;
    }

    private static SubtitleTimingService CreateService(string root, SystemProcessRunner runner, CapturingLogger logger)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(root);
        return new SubtitleTimingService(
            Options.Create(new StreamConversionOptions { ScratchDirectory = Path.Combine(root, "scratch") }),
            Options.Create(new ThumbnailOptions { FfmpegPath = "ffmpeg" }),
            runner,
            environment,
            logger,
            TimeProvider.System);
    }

    private static async Task BuildFilmAsync(
        SystemProcessRunner runner,
        string directory,
        string videoPath,
        IReadOnlyList<(long StartMs, long EndMs)> cues,
        CancellationToken cancellationToken)
    {
        var forcedPath = Path.Combine(directory, "forced.srt");
        var fullPath = Path.Combine(directory, "full.srt");
        WriteSrt(forcedPath, ForcedCues(), 0, "forced");
        WriteSrt(fullPath, cues, 0, "full");
        var arguments = new[]
        {
            "-nostdin", "-y", "-v", "error",
            "-f", "lavfi", "-i", $"color=c=black:s=64x64:r=1:d={FilmSeconds}",
            "-f", "lavfi", "-i", $"sine=frequency=440:sample_rate=8000:d={FilmSeconds}",
            "-i", forcedPath,
            "-i", fullPath,
            "-map", "0:v", "-map", "1:a", "-map", "2:s", "-map", "3:s",
            "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-af", "volume=0.01",
            "-c:s", "srt",
            "-disposition:s:0", "forced",
            videoPath,
        };
        var result = await runner.RunAsync("ffmpeg", arguments, TimeSpan.FromMinutes(3), cancellationToken);
        result.Success.ShouldBeTrue("ffmpeg must be installed for the RequiresFfmpeg proof; got " + result.FailureReason + " " + result.StandardError);
    }

    private static List<(long StartMs, long EndMs)> SpeechCues()
    {
        var random = new Random(42);
        var cues = new List<(long StartMs, long EndMs)>();
        var atMs = 5000L;
        var limitMs = (FilmSeconds * 1000L) - 10000;
        while (atMs < limitMs)
        {
            var durationMs = 1500L + (long)(random.NextDouble() * 2500);
            cues.Add((atMs, atMs + durationMs));
            atMs += durationMs + 1000 + (long)(random.NextDouble() * 4000);
        }

        return cues;
    }

    private static List<(long StartMs, long EndMs)> ForcedCues()
    {
        var cues = new List<(long StartMs, long EndMs)>();
        for (var atMs = 10000L; atMs < FilmSeconds * 1000L; atMs += 120_000)
        {
            cues.Add((atMs, atMs + 2000));
        }

        return cues;
    }

    private static void WriteSrt(string path, IReadOnlyList<(long StartMs, long EndMs)> cues, long shiftMs, string prefix)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < cues.Count; index++)
        {
            builder.Append(index + 1).Append('\n');
            builder.Append(FormatTimestamp(cues[index].StartMs + shiftMs));
            builder.Append(" --> ");
            builder.Append(FormatTimestamp(cues[index].EndMs + shiftMs));
            builder.Append('\n');
            builder.Append(prefix).Append(index).Append('\n').Append('\n');
        }

        File.WriteAllText(path, builder.ToString());
    }

    private static string FormatTimestamp(long ms)
    {
        var time = TimeSpan.FromMilliseconds(ms);
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}";
    }

    private sealed class CapturingLogger : ILogger<SubtitleTimingService>
    {
        public string? FinishedEntry { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id != 576002 || state is not IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                return;
            }

            foreach (var pair in pairs)
            {
                if (string.Equals(pair.Key, "Kind", StringComparison.OrdinalIgnoreCase))
                {
                    FinishedEntry = pair.Value?.ToString();
                }
            }
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "lamuflix-subtitle-timing-ffmpeg-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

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
