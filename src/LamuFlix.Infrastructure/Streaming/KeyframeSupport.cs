using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Streaming;

internal static class KeyframeScanParser
{
    private const int MaxScanOutputLength = 16 * 1024 * 1024;

    public static bool TryParse(string output, out KeyframeIndex? index)
    {
        index = null;
        if (string.IsNullOrWhiteSpace(output) || output.Length > MaxScanOutputLength)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(output);
            if (!TryReadRoot(document.RootElement, out var frames, out var duration)
                || !TryReadKeyframes(frames, duration, out var keyframes))
            {
                return false;
            }

            index = new KeyframeIndex(keyframes, duration);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadRoot(JsonElement root, out JsonElement frames, out double duration)
    {
        frames = default;
        duration = 0;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("frames", out frames)
            || frames.ValueKind != JsonValueKind.Array
            || !root.TryGetProperty("format", out var format)
            || format.ValueKind != JsonValueKind.Object
            || !format.TryGetProperty("duration", out var durationElement))
        {
            return false;
        }

        return TryReadDouble(durationElement, out duration) && duration > 0;
    }

    private static bool TryReadKeyframes(JsonElement frames, double duration, out List<double> keyframes)
    {
        keyframes = [];
        foreach (var frame in frames.EnumerateArray())
        {
            if (frame.ValueKind != JsonValueKind.Object
                || !frame.TryGetProperty("best_effort_timestamp_time", out var value)
                || !TryReadDouble(value, out var time)
                || time < 0)
            {
                return false;
            }

            keyframes.Add(time);
        }

        return keyframes.Count > 0 && keyframes[^1] <= duration;
    }

    private static bool TryReadDouble(JsonElement element, out double value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetDouble(out value);
        }

        return element.ValueKind == JsonValueKind.String
            && double.TryParse(
                element.GetString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
    }
}

internal static class SourceVersionIdentity
{
    public static string FromFile(string path)
    {
        var information = new FileInfo(path);
        information.Refresh();
        if (!information.Exists)
        {
            throw new FileNotFoundException("Source media not found.", path);
        }

        return Compute(Path.GetFullPath(path), information.Length, information.LastWriteTimeUtc.Ticks);
    }

    public static string Compute(string path, long length, long lastWriteUtcTicks)
    {
        var pathBytes = Encoding.UTF8.GetBytes(path);
        using var stream = new MemoryStream();
        Span<byte> prefix = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(prefix, pathBytes.Length);
        stream.Write(prefix);
        stream.Write(pathBytes);
        BinaryPrimitives.WriteInt64LittleEndian(prefix, length);
        stream.Write(prefix);
        BinaryPrimitives.WriteInt64LittleEndian(prefix, lastWriteUtcTicks);
        stream.Write(prefix);
        return Convert.ToHexString(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)))
            .ToLowerInvariant();
    }
}

internal sealed record KeyframeSidecar(string VersionHash, KeyframeIndex Index);

internal sealed class SharedScan<T>
{
    private readonly object gate = new();
    private TaskCompletionSource<T>? current;

    public Task<T> GetOrStartAsync(Func<CancellationToken, Task<T>> work)
    {
        lock (gate)
        {
            if (current is null)
            {
                var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
                current = completion;
                var shared = completion.Task;
                _ = RunAsync(work, completion);
                return shared;
            }

            return current.Task;
        }
    }

    public void AcknowledgeFailure(Task<T> task)
    {
        lock (gate)
        {
            if (current?.Task == task && task.IsFaulted)
            {
                current = null;
            }
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task<T>> work, TaskCompletionSource<T> completion)
    {
        using var cancellation = new CancellationTokenSource();
        try
        {
            var result = await work(cancellation.Token).ConfigureAwait(false);
            completion.TrySetResult(result);
            lock (gate)
            {
                if (ReferenceEquals(current, completion))
                {
                    current = null;
                }
            }
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }
}
