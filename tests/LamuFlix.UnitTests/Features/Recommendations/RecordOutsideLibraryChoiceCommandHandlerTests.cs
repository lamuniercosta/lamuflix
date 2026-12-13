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
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source, CreateStore());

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
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source, CreateStore());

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
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source, CreateStore());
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

    [Fact]
    public async Task HandleAsync_CommittedChoice_InvalidatesTheActiveVisitSnapshot()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var visits = new OutsideLibraryVisitSnapshotStore(
            new ManualTimeProvider(StartedAt), TimeSpan.FromMinutes(15));
        PublishActive(visits);
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source, visits);

        // act
        await handler.HandleAsync(
            new RecordOutsideLibraryChoiceCommand(201, OutsideLibraryChoice.Liked),
            TestContext.Current.CancellationToken);

        // assert
        visits.CaptureActive().ShouldBeNull();
        visits.CaptureChoiceGeneration().ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_FailedChoiceWrite_LeavesTheActiveVisitSnapshotValid()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.RecordOutsideLibraryChoiceAsync(
                Arg.Any<int>(), Arg.Any<OutsideLibraryChoice>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("write failed")));
        var visits = new OutsideLibraryVisitSnapshotStore(
            new ManualTimeProvider(StartedAt), TimeSpan.FromMinutes(15));
        var active = PublishActive(visits);
        var handler = new RecordOutsideLibraryChoiceCommandHandler(source, visits);

        // act
        var failure = await Should.ThrowAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new RecordOutsideLibraryChoiceCommand(201, OutsideLibraryChoice.Liked),
                TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldBe("write failed");
        visits.CaptureActive().ShouldBeSameAs(active);
        visits.CaptureChoiceGeneration().ShouldBe(0);
    }

    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static OutsideLibraryVisitSnapshotStore CreateStore() =>
        new(new ManualTimeProvider(StartedAt), TimeSpan.FromMinutes(15));

    private static OutsideLibraryVisitSnapshot PublishActive(OutsideLibraryVisitSnapshotStore visits)
    {
        var snapshot = new OutsideLibraryVisitSnapshot(
            [new OutsideLibraryRecommendation(201, "Active Visit", 2024, null, "Because you liked a similar film.")],
            StartedAt,
            visits.CaptureChoiceGeneration());
        visits.TryPublish(snapshot).ShouldBeTrue();
        return snapshot;
    }
}
