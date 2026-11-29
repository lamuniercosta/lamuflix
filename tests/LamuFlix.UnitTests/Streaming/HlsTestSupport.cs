// ReSharper disable NotAccessedPositionalProperty.Global
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Logging;

namespace LamuFlix.UnitTests.Streaming;

internal sealed class FakeConcurrencyGate(int capacity) : IConcurrencyGate
{
    private readonly SemaphoreSlim slots = new(capacity, capacity);

    public int Active => capacity - slots.CurrentCount;

    public int WaitCalls => Volatile.Read(ref waitCallsBacking);

    public Task WaitAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref waitCallsBacking);
        return slots.WaitAsync(cancellationToken);
    }

    public bool TryWait()
    {
        Interlocked.Increment(ref waitCallsBacking);
        return slots.Wait(0);
    }

    private int waitCallsBacking;

    public void Release() => slots.Release();
}

internal sealed record HlsProcessInvocation(
    string Executable,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout);

internal sealed class HlsScriptedRunner : IProcessRunner
{
    private readonly Lock gate = new();
    private readonly List<HlsProcessInvocation> invocations = [];

    public Func<HlsProcessInvocation, CancellationToken, Task<ProcessResult>> Responder { get; set; } =
        (_, _) => Task.FromResult(new ProcessResult(true, 0, string.Empty, string.Empty, null));

    public IReadOnlyList<HlsProcessInvocation> Snapshot()
    {
        lock (gate)
        {
            return [.. invocations];
        }
    }

    public Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        string? workingDirectory = null)
    {
        var invocation = new HlsProcessInvocation(executable, [.. arguments], timeout);
        lock (gate)
        {
            invocations.Add(invocation);
        }

        return Responder(invocation, cancellationToken);
    }
}

internal sealed class HlsTempRoot : IDisposable
{
    public HlsTempRoot()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "lamuflix-hls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string WriteSource(string name = "movie.mkv", string content = "source")
    {
        var path = System.IO.Path.Combine(Path, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return path;
    }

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
            // Best-effort test cleanup.
        }
    }
}

internal sealed class HlsRecordingLogger : ILogger
{
    private readonly Lock gate = new();
    private readonly List<string> entries = [];

    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (gate)
            {
                return [.. entries];
            }
        }
    }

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
        lock (gate)
        {
            entries.Add(formatter(state, exception));
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
