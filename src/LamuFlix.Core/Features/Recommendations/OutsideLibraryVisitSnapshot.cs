using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Features.Recommendations;

// One immutable admitted list pinned for a single visit, stamped with the moment it was
// built and the choice generation it was read in. The generation lets publication reject
// a build that read pre-choice state after a choice write has committed.
public sealed record OutsideLibraryVisitSnapshot(
    IReadOnlyList<OutsideLibraryRecommendation> Items,
    DateTimeOffset BuiltAtUtc,
    long ChoiceGeneration)
{
    // Copy the admitted list so later mutation of the caller's list cannot tear a visit.
    public IReadOnlyList<OutsideLibraryRecommendation> Items { get; } = Materialize(Items);

    private static IReadOnlyList<OutsideLibraryRecommendation> Materialize(
        IReadOnlyList<OutsideLibraryRecommendation> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract // runtime guard against null entries from oblivious callers
        if (items.Any(item => item is null))
        {
            throw new ArgumentException("The visit snapshot must not contain null entries.", nameof(items));
        }

        return [.. items];
    }
}

// Holds the one active visit snapshot as a DI singleton (registered in Phase 4; no static
// mutable state). Publication is an atomic, generation-checked swap: a candidate built
// from state captured before a committed choice write cannot replace the active visit,
// so choice invalidation wins over any in-flight build. Readers capture one reference
// per response and never observe a partially replaced list.
public sealed class OutsideLibraryVisitSnapshotStore
{
    private readonly object stateGate = new();

    private readonly SemaphoreSlim buildGate = new(1, 1);

    private readonly TimeProvider timeProvider;

    private readonly TimeSpan lifetime;

    private OutsideLibraryVisitSnapshot? active;

    private long choiceGeneration;

    public OutsideLibraryVisitSnapshotStore(TimeProvider timeProvider, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (lifetime <= TimeSpan.Zero || lifetime == TimeSpan.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lifetime),
                lifetime,
                "The visit lifetime must be greater than TimeSpan.Zero and not TimeSpan.MaxValue.");
        }

        this.timeProvider = timeProvider;
        this.lifetime = lifetime;
    }

    public long CaptureChoiceGeneration()
    {
        lock (stateGate)
        {
            return choiceGeneration;
        }
    }

    // Returns the single captured active snapshot, or null when there is none or it has
    // expired against the injected clock. An expired snapshot is dropped, never served.
    public OutsideLibraryVisitSnapshot? CaptureActive()
    {
        lock (stateGate)
        {
            if (active is null)
            {
                return null;
            }

            if (IsExpired(active, timeProvider.GetUtcNow()))
            {
                active = null;
                return null;
            }

            return active;
        }
    }

    // Atomically publishes the candidate when its captured generation is still current.
    // Returns false (and publishes nothing) when a choice write committed after the
    // candidate's state was read. Within one generation the last writer wins.
    public bool TryPublish(OutsideLibraryVisitSnapshot candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        lock (stateGate)
        {
            if (candidate.ChoiceGeneration != choiceGeneration)
            {
                return false;
            }

            active = candidate;
            return true;
        }
    }

    // Invalidates the active visit after a committed choice write and advances the
    // generation so any in-flight pre-choice build is rejected at publication.
    public void Invalidate()
    {
        lock (stateGate)
        {
            active = null;
            choiceGeneration++;
        }
    }

    // Serves the active visit when one is live; otherwise builds, pins and returns one
    // fresh snapshot. Builds are serialized so a cold or expired read pins exactly one
    // list, and a build that throws propagates without pinning or serving stale state.
    public Task<OutsideLibraryVisitSnapshot> GetOrBuildAsync(
        Func<long, CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
        CancellationToken cancellationToken) =>
        BuildAsync(reuseActive: true, build, cancellationToken);

    // Always builds a fresh list (the page == 1 visit boundary) and atomically replaces
    // the active snapshot with it. A throwing build leaves the previous visit untouched.
    public Task<OutsideLibraryVisitSnapshot> BuildAndPublishAsync(
        Func<long, CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
        CancellationToken cancellationToken) =>
        BuildAsync(reuseActive: false, build, cancellationToken);

    private async Task<OutsideLibraryVisitSnapshot> BuildAsync(
        bool reuseActive,
        Func<long, CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        await buildGate.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                if (reuseActive && CaptureActive() is { } warm)
                {
                    return warm;
                }

                var generation = CaptureChoiceGeneration();
                var items = await build(generation, cancellationToken);
                var candidate = new OutsideLibraryVisitSnapshot(items, timeProvider.GetUtcNow(), generation);
                if (TryPublish(candidate))
                {
                    return candidate;
                }

                // A choice committed while this build ran: the candidate holds pre-choice
                // state and must not publish. Rebuild under the new generation.
            }
        }
        finally
        {
            buildGate.Release();
        }
    }

    private bool IsExpired(OutsideLibraryVisitSnapshot snapshot, DateTimeOffset now) =>
        now >= snapshot.BuiltAtUtc && now - snapshot.BuiltAtUtc >= lifetime;
}
