using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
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
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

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
        result.Page.Items.ShouldHaveSingleItem().TmdbId.ShouldBe(100);
        result.Page.Page.ShouldBe(1);
        result.Page.PageSize.ShouldBe(20);
        result.Page.TotalCount.ShouldBe(1);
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
        result.Page.Items.ShouldBeEmpty();
        result.Page.Page.ShouldBe(1);
        result.Page.TotalCount.ShouldBe(0);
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
        result.Page.Items.Select(card => card.TmdbId).ShouldBe([300, 200]);
        result.Page.Page.ShouldBe(1);
        result.Page.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task HandleAsync_PageTwo_SlicesThePinnedRankedList()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(Snapshot(45));
        var handler = Handler(source);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 20),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Page.ShouldBe(2);
        result.Page.PageSize.ShouldBe(20);
        result.Page.TotalCount.ShouldBe(45);
        result.Page.Items.Select(card => card.TmdbId).ShouldBe(Enumerable.Range(120, 20));
        await source.Received(1).GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_SortAndFilters_ApplyThePipelineOverThePinnedList()
    {
        // arrange
        var source = new FakeCandidateSource
        {
            CurrentAdmitted =
            [
                Card(101, "Zebra", 1999, new OutsideLibrarySeed("movie:1", "Seed One")),
                Card(102, "alpha", 2024, new OutsideLibrarySeed("movie:2", "Seed Two")),
                Card(103, "Middle", null, new OutsideLibrarySeed("movie:1", "Seed One")),
            ],
        };
        var handler = Handler(source, CreateStore());

        // act
        var byTitle = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(sort: OutsideLibrarySort.Title),
            TestContext.Current.CancellationToken);
        var filtered = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(seeds: ["movie:1"]),
            TestContext.Current.CancellationToken);

        // assert
        byTitle.Page.Items.Select(card => card.TmdbId).ShouldBe([102, 103, 101]);
        filtered.Page.Items.Select(card => card.TmdbId).ShouldBe([101, 103]);
        filtered.Page.TotalCount.ShouldBe(2);
        filtered.Page.Facets.Decades.Select(facet => (facet.Decade, facet.Count)).ShouldBe([(1990, 1)]);
    }

    [Fact]
    public async Task HandleAsync_WarmVisit_MakesNoFurtherSourceCallsAndServesThePinnedList()
    {
        // arrange
        var source = new FakeCandidateSource
        {
            CurrentAdmitted =
            [
                Card(101, "First", 2001, new OutsideLibrarySeed("movie:1", "Seed One")),
                Card(102, "Second", 2002, new OutsideLibrarySeed("movie:1", "Seed One")),
                Card(103, "Third", 1990, new OutsideLibrarySeed("movie:2", "Seed Two")),
            ],
        };
        var store = CreateStore();
        var handler = Handler(source, store);

        // act
        var pageOne = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(pageSize: 2),
            TestContext.Current.CancellationToken);
        source.CurrentAdmitted = [Card(999, "Late Arrival", 2024)];
        var pageTwo = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 2),
            TestContext.Current.CancellationToken);

        // assert: zero adapter/source calls for the warm read, pinned items, totals and facets stable
        source.BuildCount.ShouldBe(1);
        pageOne.Page.Items.Select(card => card.TmdbId).ShouldBe([101, 102]);
        pageTwo.Page.Items.Select(card => card.TmdbId).ShouldBe([103]);
        pageTwo.Page.TotalCount.ShouldBe(pageOne.Page.TotalCount);
        pageTwo.Page.Facets.Seeds.ShouldBe(pageOne.Page.Facets.Seeds);
        pageTwo.Page.Facets.Decades.ShouldBe(pageOne.Page.Facets.Decades);
    }

    [Fact]
    public async Task HandleAsync_PageOneAgain_BuildsAndRepinsAFreshVisit()
    {
        // arrange
        var source = new FakeCandidateSource { CurrentAdmitted = [Card(101, "First", 2001)] };
        var handler = Handler(source, CreateStore());

        // act
        await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        source.CurrentAdmitted = [Card(202, "Fresh", 2020)];
        var secondVisit = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        var warmPage = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2),
            TestContext.Current.CancellationToken);

        // assert
        source.BuildCount.ShouldBe(2);
        secondVisit.Page.Items.Select(card => card.TmdbId).ShouldBe([202]);
        warmPage.Page.Items.ShouldBeEmpty();
        warmPage.Page.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task HandleAsync_DeferredTitleResolvingMidVisit_StaysOutUntilTheNextPageOne()
    {
        // arrange
        var source = new FakeCandidateSource
        {
            CurrentAdmitted =
            [
                Card(101, "Warm One", 2001, new OutsideLibrarySeed("movie:1", "Seed One")),
                Card(102, "Warm Two", 2002, new OutsideLibrarySeed("movie:1", "Seed One")),
            ],
        };
        var handler = Handler(source, CreateStore());
        var pageOne = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // act: the deferred title's evidence resolves between requests of the same visit
        source.CurrentAdmitted =
        [
            Card(100, "Deferred Title", 2024, new OutsideLibrarySeed("movie:1", "Seed One")),
            .. source.CurrentAdmitted,
        ];
        var warmPage = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 1),
            TestContext.Current.CancellationToken);

        // assert: warm items, total and facets are unchanged until a new page-1 visit
        warmPage.Page.Items.Select(card => card.TmdbId).ShouldBe([102]);
        warmPage.Page.Items.ShouldNotContain(card => card.TmdbId == 100);
        warmPage.Page.TotalCount.ShouldBe(pageOne.Page.TotalCount);
        warmPage.Page.Facets.Seeds.ShouldBe(pageOne.Page.Facets.Seeds);
        warmPage.Page.Facets.Decades.ShouldBe(pageOne.Page.Facets.Decades);
        source.BuildCount.ShouldBe(1);

        // act
        var nextVisit = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        nextVisit.Page.Items.Select(card => card.TmdbId).ShouldBe([100, 101, 102]);
        nextVisit.Page.TotalCount.ShouldBe(3);
        source.BuildCount.ShouldBe(2);
    }

    [Fact]
    public async Task HandleAsync_CommittedExcludingChoice_NextGetReturnsTheNextCollectionRepresentative()
    {
        // arrange
        var source = RepresentativeSource();
        var store = CreateStore();
        var handler = Handler(source, store);
        var before = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        before.Page.Items.Select(card => card.TmdbId).ShouldBe([901, 903]);

        // act: a committed PUT excludes the winner and invalidates the visit
        await new RecordOutsideLibraryChoiceCommandHandler(source, store).HandleAsync(
            new RecordOutsideLibraryChoiceCommand(901, OutsideLibraryChoice.NotInterested),
            TestContext.Current.CancellationToken);
        var after = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        after.Page.Items.Select(card => card.TmdbId).ShouldBe([902, 903]);
        after.Page.Items.ShouldNotContain(card => card.TmdbId == 901);
    }

    [Fact]
    public async Task HandleAsync_CommittedRemovalOfTheExclusion_RestoresThePriorWinner()
    {
        // arrange: the prior winner starts excluded, so the next member represents the collection
        var source = RepresentativeSource();
        source.Chosen.Add(901);
        var store = CreateStore();
        var handler = Handler(source, store);
        var before = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        before.Page.Items.Select(card => card.TmdbId).ShouldBe([902, 903]);

        // act: a committed DELETE makes the winner eligible again and invalidates the visit
        await new RemoveOutsideLibraryChoiceCommandHandler(source, store).HandleAsync(
            new RemoveOutsideLibraryChoiceCommand(901),
            TestContext.Current.CancellationToken);
        var after = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 1),
            TestContext.Current.CancellationToken);

        // assert: the cold page-2 read rebuilds and the prior winner is back as representative
        after.Page.TotalCount.ShouldBe(2);
        var active = store.CaptureActive();
        active.ShouldNotBeNull();
        active.Items.Select(card => card.TmdbId).ShouldBe([901, 903]);
        after.Page.Items.Select(card => card.TmdbId).ShouldBe([903]);
    }

    [Fact]
    public async Task HandleAsync_FailedChoiceWrite_LeavesTheActiveVisitValid()
    {
        // arrange
        var source = new FakeCandidateSource { CurrentAdmitted = [Card(101, "Pinned", 2001), Card(102, "Second", 2002)] };
        var store = CreateStore();
        var handler = Handler(source, store);
        await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        source.RecordFailure = new InvalidOperationException("choice write failed");

        // act
        await Should.ThrowAsync<InvalidOperationException>(async () =>
            await new RecordOutsideLibraryChoiceCommandHandler(source, store).HandleAsync(
                new RecordOutsideLibraryChoiceCommand(101, OutsideLibraryChoice.NotInterested),
                TestContext.Current.CancellationToken));
        var warm = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 1),
            TestContext.Current.CancellationToken);

        // assert
        source.BuildCount.ShouldBe(1);
        warm.Page.Items.Select(card => card.TmdbId).ShouldBe([102]);
    }

    [Fact]
    public async Task HandleAsync_PreChoiceBuildCompletingAfterCommit_DoesNotPublishPreChoiceState()
    {
        // arrange
        var source = RepresentativeSource();
        var store = CreateStore();
        var handler = Handler(source, store);
        var buildEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseBuild = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BuildHook = async buildNumber =>
        {
            if (buildNumber == 1)
            {
                buildEntered.SetResult();
                await releaseBuild.Task;
            }
        };

        // act: a cold read starts building from pre-choice state; a choice commits meanwhile
        var inFlight = handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 1),
            TestContext.Current.CancellationToken);
        await buildEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await new RecordOutsideLibraryChoiceCommandHandler(source, store).HandleAsync(
            new RecordOutsideLibraryChoiceCommand(901, OutsideLibraryChoice.NotInterested),
            TestContext.Current.CancellationToken);
        releaseBuild.SetResult();
        var result = await inFlight.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // assert: the pre-choice candidate never publishes; the read rebuilds post-choice
        source.BuildCount.ShouldBe(2);
        result.Page.Items.Select(card => card.TmdbId).ShouldBe([903]);
        var active = store.CaptureActive();
        active.ShouldNotBeNull();
        active.Items.Select(card => card.TmdbId).ShouldBe([902, 903]);
    }

    [Fact]
    public async Task HandleAsync_ConcurrentColdReads_BuildOnceAndEachObservesOneWholeList()
    {
        // arrange
        var source = new FakeCandidateSource
        {
            CurrentAdmitted = [Card(101, "One", 2001), Card(102, "Two", 2002)],
            BuildHook = _ => Task.Delay(25),
        };
        var handler = Handler(source, CreateStore());

        // act
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            handler.HandleAsync(
                new GetOutsideLibraryRecommendationsQuery(page: 2, pageSize: 1),
                TestContext.Current.CancellationToken)));

        // assert
        source.BuildCount.ShouldBe(1);
        foreach (var result in results)
        {
            result.Page.Items.Select(card => card.TmdbId).ShouldBe([102]);
        }
    }

    [Fact]
    public async Task HandleAsync_ColdBuildFailure_PropagatesAndPinsNothing()
    {
        // arrange
        var source = new FakeCandidateSource
        {
            CurrentAdmitted = [Card(101, "One", 2001)],
            BuildFailure = new InvalidOperationException("evidence failed"),
        };
        var store = CreateStore();
        var handler = Handler(source, store);

        // act
        var failure = await Should.ThrowAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                new GetOutsideLibraryRecommendationsQuery(page: 2),
                TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldBe("evidence failed");
        store.CaptureActive().ShouldBeNull();

        // act: once the source recovers, the same read builds and pins normally
        source.BuildFailure = null;
        var recovered = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(page: 1),
            TestContext.Current.CancellationToken);

        // assert
        recovered.Page.Items.Select(card => card.TmdbId).ShouldBe([101]);
        store.CaptureActive().ShouldNotBeNull();
    }

    [Fact]
    public async Task HandleAsync_ExpiredBuildFailure_ServesNoExpiredSnapshot()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = new OutsideLibraryVisitSnapshotStore(clock, TimeSpan.FromMinutes(15));
        var source = new FakeCandidateSource { CurrentAdmitted = [Card(101, "Stale", 2001)] };
        var handler = Handler(source, store);
        await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(16));
        source.BuildFailure = new InvalidOperationException("evidence failed");

        // act / assert
        await Should.ThrowAsync<InvalidOperationException>(async () =>
            await handler.HandleAsync(
                new GetOutsideLibraryRecommendationsQuery(page: 2),
                TestContext.Current.CancellationToken));
        store.CaptureActive().ShouldBeNull();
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
    public async Task HandleAsync_CancelledAfterSnapshotRead_ThrowsBeforeRankingAndPinsNothing()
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
        var store = CreateStore();
        var handler = Handler(source, store: store);

        // act
        var failure = await Should.ThrowAsync<OperationCanceledException>(async () =>
            await handler.HandleAsync(new GetOutsideLibraryRecommendationsQuery(), cancellation.Token));

        // assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
        store.CaptureActive().ShouldBeNull();
    }

    [Fact]
    public async Task HandleAsync_EmptySnapshot_LogsNoContributions()
    {
        // arrange
        var source = Substitute.For<IRecommendationCandidateSource>();
        source.GetOutsideLibraryRecommendationsAsync(Arg.Any<CancellationToken>())
            .Returns(new OutsideLibraryRecommendationSnapshot([], []));
        var logger = Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>();
        var handler = Handler(source, logger: logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Items.ShouldBeEmpty();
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
        var handler = Handler(source, logger: logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Items.ShouldBeEmpty();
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
        var handler = Handler(source, logger: logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Items.ShouldBeEmpty();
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
        var handler = Handler(source, logger: logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Items.ShouldBeEmpty();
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
        var handler = Handler(source, logger: logger);

        // act
        var result = await handler.HandleAsync(
            new GetOutsideLibraryRecommendationsQuery(),
            TestContext.Current.CancellationToken);

        // assert
        result.Page.Items.ShouldHaveSingleItem();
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
        result.Page.Items.ShouldHaveSingleItem().TmdbId.ShouldBe(202);
        result.Page.Items.ShouldHaveSingleItem().Reason.ShouldBe("Recommended for Seed");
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

    private static OutsideLibraryVisitSnapshotStore CreateStore() =>
        new(TimeProvider.System, TimeSpan.FromMinutes(15));

    private static GetOutsideLibraryRecommendationsQueryHandler Handler(
        IRecommendationCandidateSource source,
        OutsideLibraryVisitSnapshotStore? store = null,
        ILogger<GetOutsideLibraryRecommendationsQueryHandler>? logger = null) =>
        new(
            source,
            store ?? CreateStore(),
            Microsoft.Extensions.Options.Options.Create(new RecommendationOptions()),
            logger ?? Substitute.For<ILogger<GetOutsideLibraryRecommendationsQueryHandler>>());

    private static FakeCandidateSource RepresentativeSource() =>
        new()
        {
            AdmittedProvider = source => source.Chosen.Contains(901)
                ? [Card(902, "Next Representative", 2002, new OutsideLibrarySeed("movie:1", "Seed One")), Card(903, "Other", 2003)]
                : [Card(901, "Winner", 2001, new OutsideLibrarySeed("movie:1", "Seed One")), Card(903, "Other", 2003)],
        };

    private static OutsideLibraryRecommendation Card(
        int tmdbId,
        string title,
        int? releaseYear,
        params OutsideLibrarySeed[] seeds) =>
        new(tmdbId, title, releaseYear, null, "Recommended for Seed One", seeds);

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

    private sealed class FakeCandidateSource : IRecommendationCandidateSource
    {
        public IReadOnlyList<OutsideLibraryRecommendation> CurrentAdmitted { get; set; } = [];

        public Func<FakeCandidateSource, IReadOnlyList<OutsideLibraryRecommendation>>? AdmittedProvider { get; init; }

        public HashSet<int> Chosen { get; } = [];

        public int BuildCount { get; private set; }

        public Exception? BuildFailure { get; set; }

        public Exception? RecordFailure { get; set; }

        public Func<int, Task>? BuildHook { get; set; }

        public async Task<OutsideLibraryRecommendationSnapshot> GetOutsideLibraryRecommendationsAsync(
            CancellationToken ct)
        {
            var buildNumber = ++BuildCount;
            var admitted = AdmittedProvider?.Invoke(this) ?? CurrentAdmitted;
            if (BuildHook is { } hook)
            {
                await hook(buildNumber);
            }

            ct.ThrowIfCancellationRequested();
            if (BuildFailure is { } failure)
            {
                throw failure;
            }

            return new OutsideLibraryRecommendationSnapshot([], [], admitted);
        }

        public Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
            MovieId selectedMovieId,
            int? collectionId,
            CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<RecommendationLibrarySnapshot> GetLibraryFeaturesAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RecommendationLibraryEntryIdentities>> GetLibraryEntityIdentitiesAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RecordOutsideLibraryChoiceAsync(int tmdbId, OutsideLibraryChoice choice, CancellationToken ct)
        {
            if (RecordFailure is { } failure)
            {
                throw failure;
            }

            Chosen.Add(tmdbId);
            return Task.CompletedTask;
        }

        public Task RemoveOutsideLibraryChoiceAsync(int tmdbId, CancellationToken ct)
        {
            if (RecordFailure is { } failure)
            {
                throw failure;
            }

            Chosen.Remove(tmdbId);
            return Task.CompletedTask;
        }
    }
}
