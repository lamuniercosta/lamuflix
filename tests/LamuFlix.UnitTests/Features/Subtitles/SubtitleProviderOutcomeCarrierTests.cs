using System;
using System.Collections.Generic;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleProviderOutcomeCarrierTests
{
    [Fact]
    public void Attach_rejects_null_inputs()
    {
        // act + assert
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        Should.Throw<ArgumentNullException>(() => SubtitleProviderOutcomeCarrier.Attach(null!, []));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        Should.Throw<ArgumentNullException>(() => SubtitleProviderOutcomeCarrier.Attach(new InvalidOperationException(), null!));
    }

    [Fact]
    public void Attached_outcomes_round_trip_through_the_exception()
    {
        // arrange
        var exception = new InvalidOperationException("boom");
        var outcomes = (IReadOnlyList<SubtitleProviderOutcome>)
        [
            new("Alpha", SubtitleProviderState.Ok, SubtitleProviderReason.Ok),
            new("Beta", SubtitleProviderState.Off, SubtitleProviderReason.Off),
        ];

        // act
        SubtitleProviderOutcomeCarrier.Attach(exception, outcomes);
        var found = SubtitleProviderOutcomeCarrier.TryRead(exception, out var read);

        // assert
        found.ShouldBeTrue();
        read.ShouldBe(outcomes);
    }

    [Fact]
    public void Missing_outcomes_read_as_false()
    {
        // act
        var found = SubtitleProviderOutcomeCarrier.TryRead(new InvalidOperationException("boom"), out var read);

        // assert
        found.ShouldBeFalse();
        read.ShouldBeEmpty();
    }

    [Fact]
    public void Null_exception_reads_as_false()
    {
        // act
        var found = SubtitleProviderOutcomeCarrier.TryRead(null, out var read);

        // assert
        found.ShouldBeFalse();
        read.ShouldBeEmpty();
    }

    [Fact]
    public void Empty_outcome_list_reads_as_false()
    {
        // arrange
        var exception = new InvalidOperationException("boom");

        // act
        SubtitleProviderOutcomeCarrier.Attach(exception, []);
        var found = SubtitleProviderOutcomeCarrier.TryRead(exception, out var read);

        // assert
        found.ShouldBeFalse();
        read.ShouldBeEmpty();
    }
}
