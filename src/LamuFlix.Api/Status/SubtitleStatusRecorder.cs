using System;
using System.Threading;

namespace LamuFlix.Api.Status;

public sealed record SubtitleLastResult(string Summary, DateTimeOffset RecordedAt);

public interface ISubtitleStatusRecorder
{
    SubtitleLastResult? Current { get; }

    void RecordSearch(bool succeeded);

    void RecordDownload(bool succeeded);
}

public sealed class SubtitleStatusRecorder(TimeProvider timeProvider) : ISubtitleStatusRecorder
{
    private SubtitleLastResult? current;

    public SubtitleLastResult? Current => Volatile.Read(ref current);

    public void RecordSearch(bool succeeded) =>
        Record(succeeded ? "Subtitle search last succeeded." : "Subtitle search last failed.");

    public void RecordDownload(bool succeeded) =>
        Record(succeeded ? "Subtitle download last succeeded." : "Subtitle download last failed.");

    private void Record(string summary) =>
        Interlocked.Exchange(ref current, new SubtitleLastResult(summary, timeProvider.GetUtcNow()));
}
