using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class OutsideLibraryVisitSnapshotTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    [Fact]
    public async Task BuildAndPublishAsync_PageOne_BuildsAndAtomicallyReplacesTheActiveSnapshot()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var firstCount = 0;
        var firstBuild = await store.GetOrBuildAsync(
            _ =>
            {
                firstCount++;
                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(1, "First")]);
            },
            TestContext.Current.CancellationToken);
        firstCount.ShouldBe(1);

        // act
        var secondBuild = await store.BuildAndPublishAsync(
            _ => Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(2, "Second")]),
            TestContext.Current.CancellationToken);

        // assert
        secondBuild.ShouldNotBeSameAs(firstBuild);
        secondBuild.Items.Select(card => card.Title).ShouldBe(["Second"]);
        store.CaptureActive().ShouldBeSameAs(secondBuild);
        firstBuild.Items.Select(card => card.Title).ShouldBe(["First"]);
    }

    [Fact]
    public async Task GetOrBuildAsync_Cold_BuildsAndPinsExactlyOnce()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var buildCount = 0;

        // act
        var first = await store.GetOrBuildAsync(
            _ =>
            {
                buildCount++;
                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(1, "Only")]);
            },
            TestContext.Current.CancellationToken);
        var second = await store.GetOrBuildAsync(
            _ =>
            {
                buildCount++;
                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(2, "Other")]);
            },
            TestContext.Current.CancellationToken);

        // assert
        buildCount.ShouldBe(1);
        second.ShouldBeSameAs(first);
        first.BuiltAtUtc.ShouldBe(StartedAt);
        first.ChoiceGeneration.ShouldBe(store.CaptureChoiceGeneration());
    }

    [Fact]
    public async Task GetOrBuildAsync_WarmActive_PerformsNoBuild()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var active = Publish(store, StartedAt, "Warm");
        var buildCount = 0;

        // act
        var result = await store.GetOrBuildAsync(
            _ =>
            {
                buildCount++;
                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(2, "Fresh")]);
            },
            TestContext.Current.CancellationToken);

        // assert
        buildCount.ShouldBe(0);
        result.ShouldBeSameAs(active);
    }

    [Fact]
    public async Task GetOrBuildAsync_Expired_RebuildsAndPinsTheFreshSnapshot()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var stale = Publish(store, StartedAt, "Stale");
        var buildCount = 0;
        clock.Advance(Lifetime + TimeSpan.FromTicks(1));

        // act
        var fresh = await store.GetOrBuildAsync(
            _ =>
            {
                buildCount++;
                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(3, "Fresh")]);
            },
            TestContext.Current.CancellationToken);

        // assert
        buildCount.ShouldBe(1);
        fresh.ShouldNotBeSameAs(stale);
        fresh.Items.Select(card => card.Title).ShouldBe(["Fresh"]);
        fresh.BuiltAtUtc.ShouldBe(StartedAt + Lifetime + TimeSpan.FromTicks(1));
        store.CaptureActive().ShouldBeSameAs(fresh);
    }

    [Fact]
    public void CaptureActive_AtLifetimeBoundary_ExpiresExactlyAtTheConfiguredLifetime()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var active = Publish(store, StartedAt, "Bounded");

        // act / assert: one tick before the lifetime the visit is still active
        clock.Advance(Lifetime - TimeSpan.FromTicks(1));
        store.CaptureActive().ShouldBeSameAs(active);

        // act / assert: at the lifetime the visit is expired and no longer served
        clock.Advance(TimeSpan.FromTicks(1));
        store.CaptureActive().ShouldBeNull();
    }

    [Fact]
    public void CaptureActive_ElapsedBeyondLifetimeDespiteUtcRollback_Expires()
    {
        // arrange
        var clock = new RollbackTimeProvider(StartedAt);
        var store = new OutsideLibraryVisitSnapshotStore(clock, Lifetime);
        var active = Publish(store, StartedAt, "Bounded");
        clock.AdvanceElapsed(TimeSpan.FromMinutes(10));
        clock.RollBackUtc(TimeSpan.FromMinutes(10));

        // act / assert: ten elapsed minutes with the UTC clock back at the build time is still live
        store.CaptureActive().ShouldBeSameAs(active);

        // act / assert: twenty elapsed minutes expires the visit even though UTC shows no age
        clock.AdvanceElapsed(TimeSpan.FromMinutes(10));
        store.CaptureActive().ShouldBeNull();
    }

    [Fact]
    public void TryPublish_StaleGenerationAfterInvalidate_IsRejectedInsideTheSwap()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var preChoice = new OutsideLibraryVisitSnapshot(
            [Card(1, "PreChoice")],
            StartedAt,
            store.CaptureChoiceGeneration());

        // act
        store.Invalidate();
        var published = store.TryPublish(preChoice);

        // assert
        published.ShouldBeFalse();
        store.CaptureActive().ShouldBeNull();

        // act / assert: a build captured in the new generation publishes normally
        var postChoice = new OutsideLibraryVisitSnapshot(
            [Card(2, "PostChoice")],
            StartedAt,
            store.CaptureChoiceGeneration());
        store.TryPublish(postChoice).ShouldBeTrue();
        store.CaptureActive().ShouldBeSameAs(postChoice);
    }

    [Fact]
    public async Task GetOrBuildAsync_ChoiceInvalidatesDuringBuild_RebuildsUnderTheNewGeneration()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var buildCount = 0;

        // act
        var result = await store.GetOrBuildAsync(
            _ =>
            {
                buildCount++;
                if (buildCount == 1)
                {
                    // a choice commits while this build is reading pre-choice state
                    store.Invalidate();
                    return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(1, "PreChoice")]);
                }

                return Task.FromResult<IReadOnlyList<OutsideLibraryRecommendation>>([Card(2, "PostChoice")]);
            },
            TestContext.Current.CancellationToken);

        // assert
        buildCount.ShouldBe(2);
        result.Items.Select(card => card.Title).ShouldBe(["PostChoice"]);
        result.ChoiceGeneration.ShouldBe(1);
        store.CaptureActive().ShouldBeSameAs(result);
    }

    [Fact]
    public async Task GetOrBuildAsync_ColdBuildThrows_PropagatesAndPinsNothing()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);

        // act
        var failure = await Should.ThrowAsync<InvalidOperationException>(
            () => store.GetOrBuildAsync(
                _ => throw new InvalidOperationException("evidence failed"),
                TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldBe("evidence failed");
        store.CaptureActive().ShouldBeNull();
    }

    [Fact]
    public async Task GetOrBuildAsync_ExpiredBuildThrows_ServesNoExpiredSnapshot()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        Publish(store, StartedAt, "Stale");
        clock.Advance(Lifetime + TimeSpan.FromMinutes(1));

        // act
        await Should.ThrowAsync<InvalidOperationException>(
            () => store.GetOrBuildAsync(
                _ => throw new InvalidOperationException("evidence failed"),
                TestContext.Current.CancellationToken));

        // assert
        store.CaptureActive().ShouldBeNull();
    }

    [Fact]
    public async Task BuildAndPublishAsync_BuildThrows_KeepsThePreviousActiveSnapshot()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var active = Publish(store, StartedAt, "Active");

        // act
        await Should.ThrowAsync<InvalidOperationException>(
            () => store.BuildAndPublishAsync(
                _ => throw new InvalidOperationException("evidence failed"),
                TestContext.Current.CancellationToken));

        // assert
        store.CaptureActive().ShouldBeSameAs(active);
    }

    [Fact]
    public void TryPublish_ConcurrentSameGeneration_LastWriterWinsWithWholeListsOnly()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        var generation = store.CaptureChoiceGeneration();
        var candidates = Enumerable.Range(0, 32)
            .Select(index => new OutsideLibraryVisitSnapshot(
                [Card(index, $"Candidate{index}"), Card(1000 + index, $"Candidate{index}Again")],
                StartedAt,
                generation))
            .ToArray();
        var observed = new System.Collections.Concurrent.ConcurrentBag<OutsideLibraryVisitSnapshot>();

        // act
        Parallel.ForEach(
            candidates,
            candidate =>
            {
                store.TryPublish(candidate).ShouldBeTrue();
                var captured = store.CaptureActive();
                captured.ShouldNotBeNull();
                observed.Add(captured);
            });

        // assert: every capture is exactly one whole published candidate, never a torn mix
        foreach (var snapshot in observed)
        {
            candidates.ShouldContain(snapshot);
            snapshot.Items.Count.ShouldBe(2);
            snapshot.Items[1].Title.ShouldBe(snapshot.Items[0].Title + "Again");
        }

        var winner = store.CaptureActive();
        winner.ShouldNotBeNull();
        candidates.ShouldContain(winner);
        winner.Items.Count.ShouldBe(2);
    }

    [Fact]
    public void Invalidate_ClearsTheActiveSnapshotAndAdvancesTheChoiceGeneration()
    {
        // arrange
        var clock = new ManualTimeProvider(StartedAt);
        var store = CreateStore(clock);
        Publish(store, StartedAt, "Active");
        var generationBefore = store.CaptureChoiceGeneration();

        // act
        store.Invalidate();

        // assert
        store.CaptureActive().ShouldBeNull();
        store.CaptureChoiceGeneration().ShouldBe(generationBefore + 1);
    }

    [Fact]
    public void Snapshot_Constructor_CopiesTheAdmittedList()
    {
        // arrange
        var items = new List<OutsideLibraryRecommendation> { Card(1, "Original") };

        // act
        var snapshot = new OutsideLibraryVisitSnapshot(items, StartedAt, 0);
        items.Add(Card(2, "LaterMutation"));

        // assert
        snapshot.Items.Select(card => card.Title).ShouldBe(["Original"]);
    }

    [Fact]
    public void Snapshot_Constructor_NullEntry_Throws()
    {
        // arrange / act / assert
        var failure = Should.Throw<ArgumentException>(
            () => new OutsideLibraryVisitSnapshot(
                // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
                [Card(1, "Present"), null!],
                StartedAt,
                0));

        failure.ParamName.ShouldBe("items");
    }

    [Theory]
    [MemberData(nameof(InvalidLifetimes))]
    public void Store_Constructor_InvalidLifetime_Throws(TimeSpan lifetime)
    {
        // arrange / act / assert
        var clock = new ManualTimeProvider(StartedAt);

        var failure = Should.Throw<ArgumentOutOfRangeException>(
            () => new OutsideLibraryVisitSnapshotStore(clock, lifetime));

        failure.ParamName.ShouldBe("lifetime");
    }

    public static TheoryData<TimeSpan> InvalidLifetimes => new()
    {
        TimeSpan.Zero,
        TimeSpan.FromMinutes(-1),
        TimeSpan.MaxValue,
    };

    [Fact]
    public void Store_Constructor_NullTimeProvider_Throws() =>
        // arrange / act / assert
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        Should.Throw<ArgumentNullException>(() => new OutsideLibraryVisitSnapshotStore(null!, Lifetime))
            .ParamName.ShouldBe("timeProvider");

    private static OutsideLibraryVisitSnapshotStore CreateStore(ManualTimeProvider clock) =>
        new(clock, Lifetime);

    private static OutsideLibraryVisitSnapshot Publish(
        OutsideLibraryVisitSnapshotStore store,
        DateTimeOffset builtAtUtc,
        string title)
    {
        var snapshot = new OutsideLibraryVisitSnapshot(
            [Card(1, title)],
            builtAtUtc,
            store.CaptureChoiceGeneration());
        store.TryPublish(snapshot).ShouldBeTrue();
        return snapshot;
    }

    private static OutsideLibraryRecommendation Card(int tmdbId, string title) =>
        new(tmdbId, title, 2024, null, "Because you liked a similar film.");

    private sealed class RollbackTimeProvider : TimeProvider
    {
        private DateTimeOffset utcNow;

        private long timestamp;

        public RollbackTimeProvider(DateTimeOffset utcNow) => this.utcNow = utcNow;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow() => utcNow;

        public override long GetTimestamp() => timestamp;

        public void AdvanceElapsed(TimeSpan elapsed) => timestamp += elapsed.Ticks;

        public void RollBackUtc(TimeSpan rollback) => utcNow -= rollback;
    }
}
