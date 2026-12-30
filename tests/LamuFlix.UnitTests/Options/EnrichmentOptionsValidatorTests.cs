using System;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class EnrichmentOptionsValidatorTests
{
    [Theory]
    [InlineData("ClaimLease", 0)]
    [InlineData("ClaimLease", -1)]
    [InlineData("SweepInterval", 0)]
    [InlineData("SweepInterval", -1)]
    public void Validate_WithNonPositiveDurationNamesInvalidKey(string key, int ticks)
    {
        var options = new EnrichmentOptions { ClaimLease = TimeSpan.FromTicks(1), SweepInterval = TimeSpan.FromTicks(1) };
        if (key == nameof(EnrichmentOptions.ClaimLease))
        {
            options = options with { ClaimLease = TimeSpan.FromTicks(ticks) };
        }
        else
        {
            options = options with { SweepInterval = TimeSpan.FromTicks(ticks) };
        }

        var result = new EnrichmentOptionsValidator().Validate(Microsoft.Extensions.Options.Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(key, string.Join("; ", result.Failures), StringComparison.Ordinal);
    }
}