using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api;
using LamuFlix.Api.Status;

namespace LamuFlix.UnitTests.Status;

public sealed class StatusRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunCheapAsync_WhenOneCheckThrows_KeepsTheOtherResultAndReturnsMetadata()
    {
        // arrange
        var throwing = new FakeCheck(2, "broken", StatusKind.Cheap, _ => throw new InvalidOperationException("secret value"));
        var healthy = new FakeCheck(1, "healthy", StatusKind.Cheap, _ => Task.FromResult(new StatusCheck(
            "healthy",
            StatusKind.Cheap,
            StatusState.Ok,
            "fine",
            "no fix")));
        var runner = Runner(new FakeTimeProvider(), throwing, healthy);

        // act
        var response = await runner.RunCheapAsync(CancellationToken.None);

        // assert
        response.Checks.Count.ShouldBe(2);
        response.Checks[0].Name.ShouldBe("healthy");
        response.Checks[1].State.ShouldBe(StatusState.Failing);
        response.Checks[1].Summary.ShouldBe("The check could not be completed.");
        response.CheckedAt.ShouldBe(Now);
        response.Version.ShouldBe("v1.2.3");
        response.Commit.ShouldBe("abc123");
        response.KeySet.ShouldBe("test");
        Serialize(response).ShouldNotContain("secret value");
    }

    [Fact]
    public async Task RunCheapAsync_WhenCheckHangs_ReportsTimeoutAndStillReturns()
    {
        // arrange
        var hanging = new FakeCheck(1, "hanging", StatusKind.Cheap, async ct =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new StatusCheck("hanging", StatusKind.Cheap, StatusState.Ok, "fine", "no fix");
        });
        var runner = Runner(new ImmediateTimerTimeProvider(), hanging);

        // act
        var response = await runner.RunCheapAsync(CancellationToken.None);

        // assert
        response.Checks.ShouldHaveSingleItem().State.ShouldBe(StatusState.Failing);
        response.Checks[0].Summary.ShouldBe("The check timed out after 2 seconds.");
    }

    [Fact]
    public async Task RunCheapAsync_ExcludesLiveChecks()
    {
        // arrange
        var live = new FakeCheck(1, "live", StatusKind.Live, _ => throw new InvalidOperationException("must not run"));
        var cheap = new FakeCheck(2, "cheap", StatusKind.Cheap, _ => Task.FromResult(new StatusCheck(
            "cheap",
            StatusKind.Cheap,
            StatusState.Ok,
            "fine",
            "no fix")));
        var runner = Runner(new FakeTimeProvider(), live, cheap);

        // act
        var response = await runner.RunCheapAsync(CancellationToken.None);

        // assert
        response.Checks.ShouldHaveSingleItem().Name.ShouldBe("cheap");
    }

    [Fact]
    public void StatusEnums_SerializeByName()
    {
        // arrange
        var options = new JsonSerializerOptions();
        HttpJsonConfiguration.Apply(options);

        // act
        var json = JsonSerializer.Serialize(
            new StatusCheck("check", StatusKind.Cheap, StatusState.Failing, "summary", "fix"),
            options);

        // assert
        json.ShouldContain("\"kind\":\"cheap\"");
        json.ShouldContain("\"state\":\"failing\"");
    }

    private static StatusRunner Runner(TimeProvider timeProvider, params IStatusCheck[] checks) =>
        new(checks, timeProvider, new StatusResponseMetadata("v1.2.3", "abc123", "test"));

    private static string Serialize(StatusResponse response)
    {
        var options = new JsonSerializerOptions();
        HttpJsonConfiguration.Apply(options);
        return JsonSerializer.Serialize(response, options);
    }

    private sealed class FakeCheck(
        int order,
        string name,
        StatusKind kind,
        Func<CancellationToken, Task<StatusCheck>> run) : IStatusCheck
    {
        public int Order => order;

        public string Name => name;

        public StatusKind Kind => kind;

        public string Fix => "fix";

        public Task<StatusCheck> RunAsync(CancellationToken ct) => run(ct);
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ImmediateTimerTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            callback(state);
            return new NoopTimer();
        }

        private sealed class NoopTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
