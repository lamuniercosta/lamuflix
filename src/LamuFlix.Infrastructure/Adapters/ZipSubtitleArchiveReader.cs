using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Adapters;

public enum ZipSubtitleArchiveFailureReason
{
    InvalidArchive,
    CompressedLimitExceeded,
    ExpandedLimitExceeded,
    EntryLimitExceeded,
    UnsafeEntryName,
    NoSubtitleEntry,
    InvalidSubtitlePayload,
}

public sealed record ZipSubtitleArchiveLimits(long MaxCompressedBytes, long MaxExpandedBytes, int MaxEntries);

public sealed record ZipSubtitleArchiveResult(byte[]? Content, ZipSubtitleArchiveFailureReason? FailureReason)
{
    public bool IsSuccess => Content is not null;

    public static ZipSubtitleArchiveResult Succeeded(byte[] content) => new(content, null);

    public static ZipSubtitleArchiveResult Failed(ZipSubtitleArchiveFailureReason reason) => new(null, reason);
}

public static class ZipSubtitleArchiveReader
{
    private const int CopyBufferSize = 81_920;

    public static async Task<ZipSubtitleArchiveResult> ReadAsync(
        Stream source,
        ZipSubtitleArchiveLimits limits,
        string releaseName,
        CancellationToken cancellationToken,
        bool leaveStreamOpen = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentException.ThrowIfNullOrEmpty(releaseName);

        using var buffered = new MemoryStream();
        try
        {
            var compressedFailure = await CopyBoundedAsync(
                source,
                buffered,
                limits.MaxCompressedBytes,
                cancellationToken);
            if (compressedFailure is not null)
            {
                return ZipSubtitleArchiveResult.Failed(compressedFailure.Value);
            }

            buffered.Position = 0;
            await using var archive = new ZipArchive(buffered, ZipArchiveMode.Read, leaveOpen: true);
            return await SelectAsync(archive, limits, releaseName, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return ZipSubtitleArchiveResult.Failed(ZipSubtitleArchiveFailureReason.InvalidArchive);
        }
        finally
        {
            if (!leaveStreamOpen)
            {
                await source.DisposeAsync();
            }
        }
    }

    private static async Task<ZipSubtitleArchiveFailureReason?> CopyBoundedAsync(
        Stream source,
        MemoryStream destination,
        long limit,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[CopyBufferSize];
        long copied = 0;
        while (true)
        {
            var wanted = (int)Math.Min(buffer.Length, limit - copied + 1);
            var read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                return null;
            }

            if (copied + read > limit)
            {
                return ZipSubtitleArchiveFailureReason.CompressedLimitExceeded;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            copied += read;
        }
    }

    private static async Task<ZipSubtitleArchiveResult> SelectAsync(
        ZipArchive archive,
        ZipSubtitleArchiveLimits limits,
        string releaseName,
        CancellationToken cancellationToken)
    {
        var releaseTokens = Tokens(releaseName);
        var normalizedRelease = Normalize(releaseName);
        Candidate? best = null;
        long expanded = 0;
        var entryIndex = 0;

        foreach (var entry in archive.Entries)
        {
            if (entryIndex >= limits.MaxEntries)
            {
                return ZipSubtitleArchiveResult.Failed(ZipSubtitleArchiveFailureReason.EntryLimitExceeded);
            }

            entryIndex++;
            if (!IsSafeName(entry.FullName))
            {
                return ZipSubtitleArchiveResult.Failed(ZipSubtitleArchiveFailureReason.UnsafeEntryName);
            }

            var read = await ReadEntryAsync(entry, limits.MaxExpandedBytes - expanded, cancellationToken);
            if (read.Failure is { } failure)
            {
                return ZipSubtitleArchiveResult.Failed(failure);
            }

            expanded += read.Bytes.LongLength;
            if (!IsSubtitleName(entry.FullName) || read.Bytes.Length == 0)
            {
                continue;
            }

            var candidate = new Candidate(
                string.Equals(
                    Normalize(Path.GetFileNameWithoutExtension(entry.FullName)),
                    normalizedRelease,
                    StringComparison.Ordinal),
                SharedTokenCount(entry.FullName, releaseTokens),
                read.Bytes.LongLength,
                entry.FullName,
                read.Bytes);
            if (best is null || Outranks(candidate, best))
            {
                best = candidate;
            }
        }

        if (best is null)
        {
            return ZipSubtitleArchiveResult.Failed(ZipSubtitleArchiveFailureReason.NoSubtitleEntry);
        }

        return SubtitlePayloadValidator.IsAcceptable(best.Bytes, limits.MaxExpandedBytes)
            ? ZipSubtitleArchiveResult.Succeeded(best.Bytes)
            : ZipSubtitleArchiveResult.Failed(ZipSubtitleArchiveFailureReason.InvalidSubtitlePayload);
    }

    private static async Task<EntryRead> ReadEntryAsync(
        ZipArchiveEntry entry,
        long remaining,
        CancellationToken cancellationToken)
    {
        using var payload = new MemoryStream();
        await using var content = await entry.OpenAsync(cancellationToken);
        var buffer = new byte[CopyBufferSize];
        long count = 0;
        while (true)
        {
            var wanted = (int)Math.Min(buffer.Length, remaining - count + 1);
            var read = await content.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                return new EntryRead(null, payload.ToArray());
            }

            if (count + read > remaining)
            {
                return new EntryRead(ZipSubtitleArchiveFailureReason.ExpandedLimitExceeded, []);
            }

            await payload.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            count += read;
        }
    }

    private static bool Outranks(Candidate candidate, Candidate current)
    {
        if (candidate.ExactMatch != current.ExactMatch)
        {
            return candidate.ExactMatch;
        }

        if (candidate.SharedTokens != current.SharedTokens)
        {
            return candidate.SharedTokens > current.SharedTokens;
        }

        if (candidate.Size != current.Size)
        {
            return candidate.Size > current.Size;
        }

        return string.CompareOrdinal(candidate.Name, current.Name) < 0;
    }

    private static bool IsSubtitleName(string name) =>
        string.Equals(Path.GetExtension(name), ".srt", StringComparison.OrdinalIgnoreCase);

    private static bool IsSafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name[0] is '/' or '\\')
        {
            return false;
        }

        if (name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':')
        {
            return false;
        }

        foreach (var segment in name.Split('/', '\\'))
        {
            if (string.Equals(segment, "..", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static int SharedTokenCount(string name, HashSet<string> releaseTokens)
    {
        var shared = 0;
        foreach (var token in Tokens(Path.GetFileNameWithoutExtension(name)))
        {
            if (releaseTokens.Contains(token))
            {
                shared++;
            }
        }

        return shared;
    }

    private static HashSet<string> Tokens(string value) =>
        new(Normalize(value).Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var normalized = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            normalized.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
        }

        return normalized.ToString().Trim();
    }

    private sealed record Candidate(
        bool ExactMatch,
        int SharedTokens,
        long Size,
        string Name,
        byte[] Bytes);

    private readonly record struct EntryRead(ZipSubtitleArchiveFailureReason? Failure, byte[] Bytes);
}
