using System;
using System.Collections.Immutable;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

internal static class EmbeddingValidity
{
    public static bool IsUsable(ImmutableArray<float> vector) =>
        !vector.IsDefaultOrEmpty && IsUsable(vector.AsSpan());

    public static bool IsUsable(float[]? vector) =>
        vector is not null && IsUsable(vector.AsSpan());

    private static bool IsUsable(ReadOnlySpan<float> vector)
    {
        if (vector.Length != EmbeddingDimensions.Value)
        {
            return false;
        }

        var normSquared = 0.0;
        foreach (var value in vector)
        {
            if (!float.IsFinite(value))
            {
                return false;
            }

            normSquared += value * value;
        }

        return normSquared > 0.0;
    }
}
