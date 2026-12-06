using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RemoveOutsideLibraryChoiceCommandHandlerTests
{
    [Fact]
    public async Task HandleAsync_Choice_RemovesItOnTheSource()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RemoveOutsideLibraryChoiceCommandHandler(source);

        // act
        var result = await handler.HandleAsync(
            new RemoveOutsideLibraryChoiceCommand(201),
            TestContext.Current.CancellationToken);

        // assert
        result.ShouldBe(Unit.Value);
        await source.Received(1).RemoveOutsideLibraryChoiceAsync(201, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_NullCommand_ThrowsArgumentNullException()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RemoveOutsideLibraryChoiceCommandHandler(source);

        // act
        var failure = await Should.ThrowAsync<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            handler.HandleAsync(null!, TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("command");
        await source.DidNotReceiveWithAnyArgs().RemoveOutsideLibraryChoiceAsync(
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_CancelledRequest_ThrowsBeforeRemoving()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RemoveOutsideLibraryChoiceCommandHandler(source);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // act
        var failure = await Should.ThrowAsync<OperationCanceledException>(() =>
            handler.HandleAsync(new RemoveOutsideLibraryChoiceCommand(201), cancellation.Token));

        // assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
        await source.DidNotReceiveWithAnyArgs().RemoveOutsideLibraryChoiceAsync(
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }
}
