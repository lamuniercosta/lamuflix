using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class RuntimeComparisonTests
{
    [Fact]
    [Trait("Category", "Property")]
    public void Comparisons_AgreeWithIntegerOrdering()
    {
        Prop.ForAll<int, int>((left, right) =>
        {
            Runtime lower = new(Math.Abs(left % 10000) + 1);
            Runtime higher = new(Math.Abs(right % 10000) + 1);

            return OrderedComparisonsAgree(lower, higher)
                && NullComparisonsAgree(lower);
        }).QuickCheckThrowOnFailure();
    }

    private static bool OrderedComparisonsAgree(Runtime lower, Runtime higher)
    {
        var comparison = lower.Minutes.CompareTo(higher.Minutes);

        return lower.CompareTo(higher) == comparison
            && (lower < higher) == (comparison < 0)
            && (lower <= higher) == (comparison <= 0)
            && (lower > higher) == (comparison > 0)
            && (lower >= higher) == (comparison >= 0);
    }

    private static bool NullComparisonsAgree(Runtime lower) =>
        MissingComparisonsAgree(lower) && BothMissingComparisonsAgree();

    private static bool MissingComparisonsAgree(Runtime lower)
    {
        Runtime? missing = null;

        return (missing < lower)
            && (lower > missing)
            && !(missing > lower)
            && !(missing >= lower);
    }

    private static bool BothMissingComparisonsAgree()
    {
        Runtime? missing = null;
        Runtime? alsoMissing = null;

        return (missing <= alsoMissing)
            && (missing >= alsoMissing);
    }
}
