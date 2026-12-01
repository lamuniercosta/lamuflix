using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Api.Status;

namespace LamuFlix.UnitTests.Status;

public sealed class StatusOrderingPropertyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 30, 0, TimeSpan.Zero);

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void Runner_ReturnsCheapChecksOrderedByOrder(int[] orders)
    {
        // arrange
        var taken = orders.Take(20).ToArray();
        var checks = taken.Select((order, index) => new FakeCheck(order, $"check-{index}")).ToArray();
        var runner = new StatusRunner(checks, new FakeTimeProvider(), new StatusResponseMetadata("v1", "abc123", "test"));

        // act
        var response = runner.RunCheapAsync(CancellationToken.None).GetAwaiter().GetResult();

        // assert
        var returned = response.Checks.Select(check => check.Name).ToArray();
        var expected = checks.OrderBy(check => check.Order).Select(check => check.Name).ToArray();
        returned.ShouldBe(expected);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void Recorder_AfterAnySequence_CurrentIsNullOnlyWhenEmpty(bool[] succeeded, int[] kinds)
    {
        // arrange
        var recorder = new SubtitleStatusRecorder(new FakeTimeProvider());
        var steps = succeeded.Zip(kinds, static (ok, kind) => (ok, kind)).ToArray();

        // act
        foreach (var (ok, kind) in steps)
        {
            if (kind % 2 == 0)
            {
                recorder.RecordSearch(ok);
            }
            else
            {
                recorder.RecordDownload(ok);
            }
        }

        // assert
        var current = recorder.Current;
        if (steps.Length == 0)
        {
            current.ShouldBeNull();
            return;
        }

        current.ShouldNotBeNull();
        current.Summary.ShouldBeOneOf(
            "Subtitle search last succeeded.",
            "Subtitle search last failed.",
            "Subtitle download last succeeded.",
            "Subtitle download last failed.");
        current.RecordedAt.ShouldBe(Now);
    }

    private sealed class FakeCheck(int order, string name) : IStatusCheck
    {
        public int Order => order;

        public string Name => name;

        public StatusKind Kind => StatusKind.Cheap;

        public string Fix => "fix";

        public Task<StatusCheck> RunAsync(CancellationToken ct) =>
            Task.FromResult(new StatusCheck(Name, Kind, StatusState.Ok, "fine", Fix));
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
