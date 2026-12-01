using System;
using System.Threading.Tasks;
using LamuFlix.Api.Status;

namespace LamuFlix.UnitTests.Status;

public sealed class SubtitleStatusRecorderTests
{
    [Fact]
    public void ConcurrentObservations_KeepOneImmutableLastResult()
    {
        // arrange
        var recorder = new SubtitleStatusRecorder(TimeProvider.System);

        // act
        Parallel.For(0, 200, index =>
        {
            if (index % 2 == 0)
            {
                recorder.RecordSearch(index % 4 == 0);
            }
            else
            {
                recorder.RecordDownload(index % 4 == 1);
            }
        });

        // assert
        var current = recorder.Current;
        current.ShouldNotBeNull();
        current.Summary.ShouldBeOneOf(
            "Subtitle search last succeeded.",
            "Subtitle search last failed.",
            "Subtitle download last succeeded.",
            "Subtitle download last failed.");
        current.RecordedAt.ShouldBeLessThanOrEqualTo(TimeProvider.System.GetUtcNow());
    }
}
