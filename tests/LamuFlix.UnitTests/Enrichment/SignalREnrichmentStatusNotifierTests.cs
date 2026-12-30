using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api;
using LamuFlix.Core.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LamuFlix.UnitTests.Enrichment;

public sealed class SignalREnrichmentStatusNotifierTests
{
    private const string EventName = "EnrichmentStatusChanged";

    [Fact]
    public async Task NotifyAsync_SendThrows_IsolatesFailureAndDoesNotRethrow()
    {
        // arrange
        var (notifier, all) = CreateNotifier();
        all.SendCoreAsync(Arg.Any<string>(), Arg.Any<object?[]>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("transport down")));

        // act
        var exception = await Record.ExceptionAsync(
            () => notifier.NotifyAsync(new MovieId(7), EnrichmentStatus.Failed, CancellationToken.None));

        // assert
        exception.ShouldBeNull();
        await all.Received(1).SendCoreAsync(
            EventName,
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>());
    }

    private static (SignalREnrichmentStatusNotifier Notifier, IClientProxy All) CreateNotifier()
    {
        var all = Substitute.For<IClientProxy>();
        var clients = Substitute.For<IHubClients>();
        clients.All.Returns(all);
        var hubContext = Substitute.For<IHubContext<EnrichmentHub>>();
        hubContext.Clients.Returns(clients);
        var notifier = new SignalREnrichmentStatusNotifier(
            hubContext,
            NullLogger<SignalREnrichmentStatusNotifier>.Instance);
        return (notifier, all);
    }
}
