// ReSharper disable NullableWarningSuppressionIsUsed
// Targeted DEV-575 AC13 support: Q10 fixtures, tool probe and a real child process for hang evidence.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;

namespace LamuFlix.IntegrationTests;

internal static class Dev575Ac13Support
{
    public static string Fixture(string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "DEV575", fileName));
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("DEV-575 AC13 fixture is missing; regenerate it with Fixtures/DEV575/generate-fixtures.sh.", path);
        }

        return path;
    }

    public static async Task WaitForRunCompletionAsync(
        IStreamConversionService service,
        CancellationToken cancellationToken)
    {
        var scheduler = typeof(StreamConversionService)
            .GetField("hlsScheduler", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(service)!;
        var runs = (System.Collections.IEnumerable)scheduler.GetType().GetProperty("Runs")!.GetValue(scheduler)!;
        foreach (var run in runs)
        {
            var source = (TaskCompletionSource)run!.GetType().GetProperty("Completion")!.GetValue(run)!;
            await source.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public static async Task EnsureToolsAvailableAsync()
    {
        var runner = new SystemProcessRunner();
        foreach (var tool in new[] { "ffmpeg", "ffprobe" })
        {
            var result = await runner.RunAsync(
                tool,
                ["-version"],
                TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if (!result.Success)
            {
                throw new InvalidOperationException(
                    $"DEV-575 AC13 requires {tool} on PATH; the integration suite never skips when it is missing. " +
                    $"Probe failure: {result.FailureReason ?? "no exit code"}.");
            }
        }
    }
}

internal sealed class Ac13LibraryFile(string fixtureName) : IDisposable
{
    public string Path { get; } = Copy(fixtureName);

    public void Dispose()
    {
        try
        {
            File.Delete(Path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best-effort temporary library cleanup.
        }
    }

    private static string Copy(string fixtureName)
    {
        var path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "lamuflix-dev575-ac13-" + Guid.NewGuid().ToString("N") + ".mkv");
        File.Copy(Dev575Ac13Support.Fixture(fixtureName), path);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return path;
    }
}

internal sealed class TemporaryHlsScratch : IDisposable
{
    public TemporaryHlsScratch()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "lamuflix-dev575-scratch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best-effort scratch cleanup.
        }
    }
}

internal sealed record ChildIdentity(int Id, DateTime StartedAtUtc)
{
    public bool IsAlive
    {
        get
        {
            foreach (var process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.Id == Id && process.StartTime.ToUniversalTime() == StartedAtUtc)
                        {
                            return true;
                        }
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or PlatformNotSupportedException)
                    {
                        // The process exited between enumeration and inspection.
                    }
                }
            }

            return false;
        }
    }
}

// Delegates probe/scan calls to the real runner. HLS runs are replaced by a real ffmpeg child that
// outlives its output files, so the scheduler's silence stop and process identity are observable.
internal sealed class HangProcessRunner : IProcessRunner, IDisposable
{
    private readonly SystemProcessRunner real = new();
    private readonly TaskCompletionSource<ChildIdentity> started =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock gate = new();
    private Process? child;

    public Task<ChildIdentity> Started => started.Task;

    public Task Exited => exited.Task;

    public IReadOnlyList<string> Invocations
    {
        get
        {
            lock (gate)
            {
                return [.. invocations];
            }
        }
    }

    private readonly List<string> invocations = [];

    public Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        string? workingDirectory = null)
    {
        lock (gate)
        {
            invocations.Add(executable);
        }

        if (!arguments.Contains("hls", StringComparer.Ordinal))
        {
            return real.RunAsync(executable, arguments, timeout, cancellationToken);
        }

        var staging = Path.GetDirectoryName(ArgumentAfter(arguments, "-hls_segment_filename"))
            ?? throw new InvalidOperationException("The staging directory was not in the ffmpeg arguments.");
        var final = Directory.GetParent(staging)?.FullName
            ?? throw new InvalidOperationException("The media directory was not in the ffmpeg arguments.");
        File.WriteAllBytes(Path.Combine(final, "init.mp4"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(final, "seg-0.m4s"), [5, 6, 7, 8]);

        var startInfo = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in new[]
        {
            "-nostdin", "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo",
            "-t", "300", "-f", "null", "-",
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The forced-hang child process did not start.");
        lock (gate)
        {
            child = process;
        }

        var completion = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        started.TrySetResult(new ChildIdentity(process.Id, process.StartTime.ToUniversalTime()));
        // ReSharper disable once MethodSupportsCancellation
        _ = process.StandardOutput.ReadToEndAsync();
        // ReSharper disable once MethodSupportsCancellation
        _ = process.StandardError.ReadToEndAsync();
        _ = ObserveAsync(process, cancellationToken, completion);
        return completion.Task;
    }

    public void Dispose()
    {
        Process? process;
        lock (gate)
        {
            process = child;
            child = null;
        }

        if (process is not null && !process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }

        process?.Dispose();
    }

    private async Task ObserveAsync(
        Process process,
        CancellationToken cancellationToken,
        TaskCompletionSource<ProcessResult> completion)
    {
        try
        {
            await using var registration = cancellationToken.Register(() =>
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                completion.TrySetCanceled(cancellationToken);
            });
            // ReSharper disable once MethodSupportsCancellation
            await process.WaitForExitAsync().ConfigureAwait(false);
            completion.TrySetResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));
            exited.TrySetResult();
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            completion.TrySetException(exception);
            exited.TrySetResult();
        }
    }

    private static string ArgumentAfter(IReadOnlyList<string> arguments, string name)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == name)
            {
                return arguments[index + 1];
            }
        }

        throw new InvalidOperationException($"Missing {name} in the ffmpeg arguments.");
    }
}
