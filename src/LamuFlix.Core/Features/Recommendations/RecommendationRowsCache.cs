using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class RecommendationRowsCache
{
    private const int MaxAgeHours = 1;

    private readonly object gate = new();
    private Entry? entry;

    public static TimeSpan MaxAge => TimeSpan.FromHours(MaxAgeHours);

    public bool TryGet(string version, DateTimeOffset now, [NotNullWhen(true)] out GetRecommendationRowsResult? result)
    {
        ArgumentNullException.ThrowIfNull(version);
        lock (gate)
        {
            if (entry is not null
                && string.Equals(entry.Version, version, StringComparison.Ordinal)
                && IsFresh(entry.ComputedAt, now))
            {
                result = DeepCopy(entry.Result);
                return true;
            }
        }

        result = null;
        return false;
    }

    public void Store(string version, DateTimeOffset computedAt, GetRecommendationRowsResult result)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(result);
        var copy = DeepCopy(result);
        lock (gate)
        {
            entry = new Entry(version, computedAt, copy);
        }
    }

    private static bool IsFresh(DateTimeOffset computedAt, DateTimeOffset now)
    {
        var age = now - computedAt;
        return age >= TimeSpan.Zero && age < MaxAge;
    }

    private static GetRecommendationRowsResult DeepCopy(GetRecommendationRowsResult result)
    {
        var rows = ImmutableArray.CreateBuilder<RecommendationComposedRow>(result.Rows.Count);
        foreach (var row in result.Rows)
        {
            rows.Add(row with
            {
                Items = CopyItems(row.Items),
                SeeAll = row.SeeAll is { } seeAll ? CopySeeAll(seeAll) : null,
            });
        }

        return new GetRecommendationRowsResult(result.HasSeeds, rows.ToImmutable());
    }

    private static ImmutableArray<RecommendationRowItem> CopyItems(
        System.Collections.Generic.IReadOnlyList<RecommendationRowItem> items) =>
        items is ImmutableArray<RecommendationRowItem> immutable
            ? immutable
            : [.. items];

    private static RecommendationSeeAllTarget CopySeeAll(RecommendationSeeAllTarget seeAll) =>
        seeAll with
        {
            GenreIds = seeAll.GenreIds is { } genreIds ? [.. genreIds] : null,
            ActorIds = seeAll.ActorIds is { } actorIds ? [.. actorIds] : null,
        };

    private sealed record Entry(string Version, DateTimeOffset ComputedAt, GetRecommendationRowsResult Result);
}
