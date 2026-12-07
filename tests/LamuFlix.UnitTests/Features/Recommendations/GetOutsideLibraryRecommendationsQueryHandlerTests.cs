using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryHandlerTests
{
    [Fact]
    public async Task HandleAsync_LocalSnapshotOnly_ReturnsRankedCards()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(Snapshot());
        var handler = Handler(source);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldHaveSingleItem().TmdbId.ShouldBe(100);
        result.Batch.ShouldBe(1);
        await source.Received(1).GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_EmptySnapshot_ReturnsEmptyList()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot([], []));
        var handler = Handler(source);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldBeEmpty();
        result.Batch.ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_SnapshotWithAdmittedCards_ReturnsThemInSnapshotOrder()
    {
        // arrange
        OutsideLibraryRecommendation[] admitted =
        [
            new(300, "Third", 2003, null, "Recommended for Seed 2"),
            new(200, "Second", 2002, null, "Recommended for Seed 1"),
        ];
        var snapshot = new OutsideLibraryRecommendationSnapshot([], [], admitted);
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(snapshot);
        var handler = Handler(source);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.Select(card => card.TmdbId).ShouldBe([300, 200]);
        result.Batch.ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_RequestedBatch_IsPassedToTheSourceAndServedBack()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>(), 3)
            .Returns(new OutsideLibraryRecommendationSnapshot([], [],
                [new OutsideLibraryRecommendation(301, "Third", 2003, null, "Recommended for Seed 1")])
            {
                ServedBatch = 3,
            });

        // act
        var result = await Handler(source).HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(3),
            TestContext.Current.CancellationToken);

        // assert
        result.Batch.ShouldBe(3);
        result.Cards.Select(card => card.TmdbId).ShouldBe([301]);
        await source.Received(1).GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>(), 3);
    }

    [Fact]
    public async Task HandleAsync_LocalSnapshotOnly_UsesRequestedBatchWhenRankingSpansBatches()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>(), 2)
            .Returns(Snapshot(45));

        // act
        var result = await Handler(source).HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(2),
            TestContext.Current.CancellationToken);

        // assert
        result.Batch.ShouldBe(2);
        result.Cards.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(120, 20));
    }

    [Fact]
    public async Task HandleAsync_CancelledRequest_DoesNotReadTheSource()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        var handler = Handler(source);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // act
        var failure = await Should.ThrowAsync<OperationCanceledException>(async () =>
            await handler.HandleAsync(new GetOutsideLibraryRecommendationsQuery(), cancellation.Token));

        // assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
        await source.DidNotReceiveWithAnyArgs()
            .GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_CancelledAfterSnapshotRead_ThrowsBeforeRanking()
    {
        // arrange
        using var cancellation = new CancellationTokenSource();
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                // ReSharper disable once AccessToDisposedClosure // cancellation runs before disposal within the test
                cancellation.Cancel();
                return Snapshot();
            });
        var handler = Handler(source);

        // act
        var failure = await Should.ThrowAsync<OperationCanceledException>(async () =>
            await handler.HandleAsync(new GetOutsideLibraryRecommendationsQuery(), cancellation.Token));

        // assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
    }

    [Fact]
    public async Task HandleAsync_EmptySnapshot_LogsNoContributions()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot([], []));
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldBeEmpty();
        ShouldLogEmptyReason(logger, "no-contributions");
    }

    [Fact]
    public async Task HandleAsync_UntitledContributions_LogsNoRankedCandidates()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot([Seed(1, null), Seed(2, null)], []));
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldBeEmpty();
        ShouldLogEmptyReason(logger, "no-ranked-candidates");
    }

    [Fact]
    public async Task HandleAsync_AdmittedCardsEmpty_LogsNoAdmittedCandidates()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot(
                [Seed(1), Seed(2)],
                [],
                []));
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldBeEmpty();
        ShouldLogEmptyReason(logger, "no-admitted-candidates");
    }

    [Theory]
    [InlineData(22, 3, "omdb-quota-exhausted", "unresolved-evidence")]
    [InlineData(22, 0, null, "imdb-floor-rejected")]
    public async Task HandleAsync_AdmittedCardsEmpty_LogsEvidenceDiagnostics(
        int rejected,
        int deferred,
        string? limit,
        string reason)
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot([Seed(1), Seed(2)], [], [])
            {
                AdmissionDiagnostics = new OutsideLibraryAdmissionDiagnostics(rejected, deferred, limit),
            });
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldBeEmpty();
        ShouldLogEmptyReason(logger, $"reason={reason} contributions=2 ranked={rejected + deferred} "
            + $"imdbFloorRejected={rejected} evidenceDeferred={deferred} evidenceLimit={limit ?? "(null)"}");
    }

    [Fact]
    public async Task HandleAsync_NonEmptyResult_DoesNotLogEmpty()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(Snapshot());
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldHaveSingleItem();
        logger.DidNotReceiveWithAnyArgs().Log(
            LogLevel.Information,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task HandleAsync_ChosenIdFilteredBySource_SurvivorFillsTheSlot()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot(
            [
                new OutsideLibraryRecommendationContribution(
                    new MovieId(3), "Seed", Review.Liked, false, false, 202, "Survivor", 2002, null),
            ], []));

        // act
        var result = await Handler(source).HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Cards.ShouldHaveSingleItem().TmdbId.ShouldBe(202);
        result.Cards.ShouldHaveSingleItem().Reason.ShouldBe("Recommended for Seed");
    }

    private static void ShouldLogEmptyReason(
        ILogger<GetOutsideLibraryRecommendationsQueryHandler> logger,
        string reason) =>
        logger.Received(1).Log(
            LogLevel.Information,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => MatchesReason(state, reason)),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());

    private static bool MatchesReason(object? state, string reason) =>
        state?.ToString()?.Contains(reason, StringComparison.Ordinal) == true;

    private static GetOutsideLibraryRecommendationsQueryHandler Handler(
        IRecommendationCandidateSource source,
        ILogger<GetOutsideLibraryRecommendationsQueryHandler>? logger = null) =>
        new(
            source,
            Microsoft.Extensions.Options.Options.Create(new RecommendationOptions()),
            logger ?? Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>());

    private static OutsideLibraryRecommendationContribution Seed(
        int sourceId,
        string? title = "Candidate",
        int tmdbId = 100) =>
        new(
            new MovieId(sourceId),
            "Seed",
            Review.Liked,
            false,
            false,
            tmdbId,
            title,
            2001,
            null);

    private static OutsideLibraryRecommendationSnapshot Snapshot(int count = 1) =>
        new([.. Enumerable.Range(0, count).Select(index => Seed(index + 1, $"Candidate {index + 1}", 100 + index))], []);
}
