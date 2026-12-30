using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class ReleaseYearComparisonTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Category", "Property")]
    public void Comparisons_AgreeWithIntegerOrdering()
    {
        Prop.ForAll<int, int>((left, right) =>
        {
            ReleaseYear lower = new(1888 + Math.Abs(left % 138), Now);
            ReleaseYear higher = new(1888 + Math.Abs(right % 138), Now);

            return OrderedComparisonsAgree(lower, higher)
                && NullComparisonsAgree(lower);
        }).QuickCheckThrowOnFailure();
    }

    private static bool OrderedComparisonsAgree(ReleaseYear lower, ReleaseYear higher)
    {
        var comparison = lower.Value.CompareTo(higher.Value);

        return lower.CompareTo(higher) == comparison
            && (lower < higher) == (comparison < 0)
            && (lower <= higher) == (comparison <= 0)
            && (lower > higher) == (comparison > 0)
            && (lower >= higher) == (comparison >= 0);
    }

    private static bool NullComparisonsAgree(ReleaseYear lower) =>
        MissingComparisonsAgree(lower) && BothMissingComparisonsAgree();

    private static bool MissingComparisonsAgree(ReleaseYear lower)
    {
        ReleaseYear? missing = null;

        return (missing < lower)
            && (lower > missing)
            && !(missing > lower)
            && !(missing >= lower);
    }

    private static bool BothMissingComparisonsAgree()
    {
        ReleaseYear? missing = null;
        ReleaseYear? alsoMissing = null;

        return (missing <= alsoMissing)
            && (missing >= alsoMissing);
    }
}
