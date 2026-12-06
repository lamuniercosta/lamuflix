using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecordOutsideLibraryChoiceCommandHandlerTests
{
    [Fact]
    public async Task HandleAsync_Choice_RecordsItOnTheSource()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source);

        // act
        var result = await handler.HandleAsync(
            new RecordOutsideLibraryChoiceCommand(201, OutsideLibraryChoice.Liked),
            TestContext.Current.CancellationToken);

        // assert
        result.ShouldBe(Unit.Value);
        await source.Received(1).RecordOutsideLibraryChoiceAsync(
            201,
            OutsideLibraryChoice.Liked,
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_NullCommand_ThrowsArgumentNullException()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source);

        // act
        var failure = await Should.ThrowAsync<ArgumentNullException>(() =>
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            handler.HandleAsync(null!, TestContext.Current.CancellationToken));

        // assert
        failure.ParamName.ShouldBe("command");
        await source.DidNotReceiveWithAnyArgs().RecordOutsideLibraryChoiceAsync(
            Arg.Any<int>(),
            Arg.Any<OutsideLibraryChoice>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_CancelledRequest_ThrowsBeforeRecording()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // act
        var failure = await Should.ThrowAsync<OperationCanceledException>(() =>
            handler.HandleAsync(
                new RecordOutsideLibraryChoiceCommand(201, OutsideLibraryChoice.Watched),
                cancellation.Token));

        // assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
        await source.DidNotReceiveWithAnyArgs().RecordOutsideLibraryChoiceAsync(
            Arg.Any<int>(),
            Arg.Any<OutsideLibraryChoice>(),
            Arg.Any<CancellationToken>());
    }
}
