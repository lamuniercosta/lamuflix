using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record OutsideLibraryVisitSnapshot(
    IReadOnlyList<OutsideLibraryRecommendation> Items,
    DateTimeOffset BuiltAtUtc,
    long ChoiceGeneration)
{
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

public sealed class OutsideLibraryVisitSnapshotStore
{
    private readonly object stateGate = new();

    private readonly SemaphoreSlim buildGate = new(1, 1);

    private readonly TimeProvider timeProvider;

    private readonly TimeSpan lifetime;

    private OutsideLibraryVisitSnapshot? active;

    private long activeTimestamp;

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

    public OutsideLibraryVisitSnapshot? CaptureActive()
    {
        lock (stateGate)
        {
            if (active is null)
            {
                return null;
            }

            if (IsExpired(active))
            {
                active = null;
                return null;
            }

            return active;
        }
    }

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
            activeTimestamp = timeProvider.GetTimestamp();
            return true;
        }
    }

    public void Invalidate()
    {
        lock (stateGate)
        {
            active = null;
            choiceGeneration++;
        }
    }

    public Task<OutsideLibraryVisitSnapshot> GetOrBuildAsync(
        Func<CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
        CancellationToken cancellationToken) =>
        BuildAsync(reuseActive: true, build, cancellationToken);

    public Task<OutsideLibraryVisitSnapshot> BuildAndPublishAsync(
        Func<CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
        CancellationToken cancellationToken) =>
        BuildAsync(reuseActive: false, build, cancellationToken);

    private async Task<OutsideLibraryVisitSnapshot> BuildAsync(
        bool reuseActive,
        Func<CancellationToken, Task<IReadOnlyList<OutsideLibraryRecommendation>>> build,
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
                var items = await build(cancellationToken);
                var candidate = new OutsideLibraryVisitSnapshot(items, timeProvider.GetUtcNow(), generation);
                if (TryPublish(candidate))
                {
                    return candidate;
                }
            }
        }
        finally
        {
            buildGate.Release();
        }
    }

    private bool IsExpired(OutsideLibraryVisitSnapshot snapshot)
    {
        if (timeProvider.GetElapsedTime(activeTimestamp) >= lifetime)
        {
            return true;
        }

        var now = timeProvider.GetUtcNow();
        return now >= snapshot.BuiltAtUtc && now - snapshot.BuiltAtUtc >= lifetime;
    }
}
