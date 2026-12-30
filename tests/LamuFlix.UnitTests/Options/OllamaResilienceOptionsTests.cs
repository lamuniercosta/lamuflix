using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class OllamaResilienceOptionsTests
{
    public static TheoryData<string, string, string, string, bool> CrossFieldEdges =>
        new()
        {
            { "00:00:00.500", "00:00:00.500", "00:00:01.000", string.Empty, true },
            { "00:00:00.500", "00:00:00.400", "00:00:01.000", nameof(OllamaResilienceOptions.AttemptTimeout), false },
            { "00:00:00.500", "00:00:00.500", "00:00:00.999", nameof(OllamaResilienceOptions.SamplingDuration), false },
        };

    [Theory]
    [MemberData(nameof(CrossFieldEdges))]
    public void TryValidateObject_CrossFieldRules_EnforceTheStandardHandlerInvariants(
        string attemptTimeout,
        string totalTimeout,
        string samplingDuration,
        string blamedMember,
        bool expectedValid)
    {
        // arrange
        var options = new OllamaResilienceOptions
        {
            AttemptTimeout = Parse(attemptTimeout),
            TotalTimeout = Parse(totalTimeout),
            SamplingDuration = Parse(samplingDuration),
        };

        // act
        var results = Validate(options);

        // assert
        AssertEdge(results, blamedMember, expectedValid);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Validate_DurationsMeetingTheCrossFieldRules_AreAccepted(int attemptTicks, int totalExtraTicks, int samplingExtraTicks)
    {
        var attempt = TimeSpan.FromTicks(100_000 + (uint)attemptTicks % 36_000_000_000L);
        var total = attempt + TimeSpan.FromTicks((uint)totalExtraTicks % (TimeSpan.FromDays(1).Ticks - attempt.Ticks));
        var samplingFloor = Math.Max(attempt.Ticks * 2, TimeSpan.FromMilliseconds(500).Ticks);
        var sampling = TimeSpan.FromTicks(samplingFloor)
            + TimeSpan.FromTicks((uint)samplingExtraTicks % (TimeSpan.FromDays(1).Ticks - samplingFloor));

        var options = new OllamaResilienceOptions
        {
            AttemptTimeout = attempt,
            TotalTimeout = total,
            SamplingDuration = sampling,
        };

        return Validate(options).Count == 0;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Validate_AttemptTimeoutLargerThanTotalTimeout_IsRejected(int attemptTicks, int extraTicks)
    {
        var total = TimeSpan.FromTicks(100_000 + (uint)extraTicks % 36_000_000_000L);
        var attempt = total + TimeSpan.FromTicks(1 + ((uint)attemptTicks % 1_000_000));

        var options = new OllamaResilienceOptions
        {
            AttemptTimeout = attempt,
            TotalTimeout = total,
            SamplingDuration = TimeSpan.FromDays(1),
        };

        return Validate(options)
            .SelectMany(result => result.MemberNames)
            .Contains(nameof(OllamaResilienceOptions.AttemptTimeout));
    }

    [Fact]
    public void TryValidateObject_AttemptTimeoutAboveTotalTimeout_MessageNamesBothBounds()
    {
        // arrange
        var options = new OllamaResilienceOptions
        {
            AttemptTimeout = TimeSpan.FromSeconds(20),
            TotalTimeout = TimeSpan.FromSeconds(10),
            SamplingDuration = TimeSpan.FromDays(1),
        };

        // act
        var results = Validate(options);

        // assert
        results.Select(result => result.ErrorMessage).ShouldContain("AttemptTimeout must be less than or equal to TotalTimeout; got 00:00:20 and 00:00:10.");
    }

    [Fact]
    public void TryValidateObject_SamplingDurationBelowTwiceAttemptTimeout_MessageNamesBothBounds()
    {
        // arrange
        var options = new OllamaResilienceOptions
        {
            AttemptTimeout = TimeSpan.FromSeconds(10),
            TotalTimeout = TimeSpan.FromSeconds(30),
            SamplingDuration = TimeSpan.FromSeconds(10),
        };

        // act
        var results = Validate(options);

        // assert
        results.Select(result => result.ErrorMessage).ShouldContain("SamplingDuration must be at least twice AttemptTimeout; got 00:00:10 and 00:00:10.");
    }

    private static TimeSpan Parse(string value) => TimeSpan.Parse(value, CultureInfo.InvariantCulture);

    private static IReadOnlyList<ValidationResult> Validate(OllamaResilienceOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    private static void AssertEdge(IReadOnlyList<ValidationResult> results, string memberName, bool expectedValid)
    {
        if (expectedValid)
        {
            results.ShouldBeEmpty();
            return;
        }

        results.SelectMany(result => result.MemberNames).ShouldContain(memberName);
    }
}
