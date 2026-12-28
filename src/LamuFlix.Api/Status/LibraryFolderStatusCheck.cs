using System;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api.Status;

public interface IStatusCheck
{
    int Order { get; }

    string Name { get; }

    StatusKind Kind { get; }

    string Fix { get; }

    Task<StatusCheck> RunAsync(CancellationToken ct);
}

public sealed class LibraryFolderStatusCheck(
    IOptions<LibraryOptions> library,
    IOptions<SubtitlesOptions> subtitles,
    IFileSystem fileSystem) : IStatusCheck
{
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string CheckName = "library folder";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string FixText = "Set Library:RootPath to an absolute folder that exists and is readable.";

    public int Order => 1;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Cheap;

    public string Fix => FixText;

    public Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = library.Value.RootPath;
        if (string.IsNullOrWhiteSpace(root))
        {
            return Task.FromResult(Result(StatusState.Off, "Library:RootPath is not configured."));
        }

        if (!fileSystem.Path.IsPathFullyQualified(root))
        {
            return Task.FromResult(Result(StatusState.Failing, "Library:RootPath is not an absolute path."));
        }

        if (!fileSystem.Directory.Exists(root))
        {
            return Task.FromResult(Result(StatusState.Failing, $"Library:RootPath folder does not exist: {root}."));
        }

        if (!IsReadable(root))
        {
            return Task.FromResult(Result(StatusState.Failing, $"Library:RootPath folder cannot be read: {root}."));
        }

        if (subtitles.Value.SaveEnabled && !IsWritable(root))
        {
            return Task.FromResult(Result(StatusState.Failing, $"Library:RootPath folder cannot be written: {root}."));
        }

        return Task.FromResult(Result(StatusState.Ok, $"Library folder is available: {root}."));
    }

    private StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);

    private bool IsReadable(string root)
    {
        try
        {
            _ = fileSystem.Directory.EnumerateFileSystemEntries(root).Take(1).ToArray();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool IsWritable(string root)
    {
        var probe = fileSystem.Path.Combine(root, $".lamuflix-status-probe-{Guid.NewGuid():N}.tmp");
        try
        {
            using var stream = fileSystem.File.Create(probe);
            stream.WriteByte(0);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try
            {
                if (fileSystem.File.Exists(probe))
                {
                    fileSystem.File.Delete(probe);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup; a failed delete must not mask the probe result.
            }
        }
    }
}
