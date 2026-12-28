using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Status;
using Microsoft.Extensions.DependencyInjection;

namespace LamuFlix.UnitTests.Status;

public sealed class LiveStatusFlightTests
{
    [Fact]
    public async Task RunAsync_WhenTwoCallersOverlap_RunsTheProbeOnceAndSharesTheResult()
    {
        // arrange
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new GateCheck(gate.Task);
        var flight = Flight(check);
        var first = flight.RunAsync(CancellationToken.None);
        await check.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        // act
        var second = flight.RunAsync(CancellationToken.None);
        gate.TrySetResult();
        var firstResponse = await first;
        var secondResponse = await second;

        // assert
        check.Calls.ShouldBe(1);
        secondResponse.ShouldBeSameAs(firstResponse);
        secondResponse.Checks.ShouldHaveSingleItem().Name.ShouldBe("probe");
    }

    [Fact]
    public async Task RunAsync_WhenOneCallerCancels_TheOtherCallerStillCompletes()
    {
        // arrange
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new GateCheck(gate.Task);
        var flight = Flight(check);
        using var cancelled = new CancellationTokenSource();
        var cancelledCall = flight.RunAsync(cancelled.Token);
        await check.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        var survivingCall = flight.RunAsync(CancellationToken.None);

        // act
        await cancelled.CancelAsync();
        await Assert.ThrowsAsync<TaskCanceledException>(() => cancelledCall);
        gate.TrySetResult();
        var response = await survivingCall;

        // assert
        response.Checks.ShouldHaveSingleItem().State.ShouldBe(StatusState.Ok);
        check.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_AfterCompletion_ClearsTheCompletedFlight()
    {
        // arrange
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new GateCheck(gate.Task);
        var flight = Flight(check);
        var first = flight.RunAsync(CancellationToken.None);
        await check.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        gate.TrySetResult();

        // act
        await first;

        // assert
        var field = typeof(LiveStatusFlight).GetField("flight", BindingFlags.Instance | BindingFlags.NonPublic);
        field.ShouldNotBeNull().GetValue(flight).ShouldBeNull();
    }

    private static LiveStatusFlight Flight(IStatusCheck check)
    {
        var services = new ServiceCollection();
        services.AddScoped<IStatusCheck>(_ => check);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new StatusResponseMetadata("v1.2.3", "abc123", "test"));
        services.AddSingleton<LiveStatusFlight>();
        return services.BuildServiceProvider().GetRequiredService<LiveStatusFlight>();
    }

    private sealed class GateCheck(Task gate) : IStatusCheck
    {
        private int calls;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls => Volatile.Read(ref calls);

        public int Order => 1;

        public string Name => "probe";

        public StatusKind Kind => StatusKind.Live;

        public string Fix => "fix";

        public async Task<StatusCheck> RunAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            Entered.TrySetResult();
            await gate.WaitAsync(ct);
            return new StatusCheck(Name, Kind, StatusState.Ok, "fine", Fix);
        }
    }
}
