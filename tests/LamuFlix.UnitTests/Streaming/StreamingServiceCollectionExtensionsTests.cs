using System;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class StreamingServiceCollectionExtensionsTests
{
    [Fact]
    public void StreamConversionOptionsValidator_ReportsBothInvalidConcurrencyAndExpiry()
    {
        // arrange
        var validator = new StreamConversionOptionsValidator();
        var options = new StreamConversionOptions
        {
            MaxConcurrentConversions = 0,
            IdleExpiry = TimeSpan.Zero,
        };

        // act
        var result = validator.Validate(null, options);

        // assert
        result.Succeeded.ShouldBeFalse();
        (result.Failures ?? []).ShouldContain($"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.MaxConcurrentConversions)} must be greater than zero.");
        (result.Failures ?? []).ShouldContain($"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.IdleExpiry)} must be greater than zero.");
    }

    [Fact]
    public void StreamConversionOptionsValidator_ReportsBothInvalidSizeAndScratch()
    {
        // arrange
        var validator = new StreamConversionOptionsValidator();
        var options = new StreamConversionOptions { ScratchSizeLimitBytes = 0, ScratchDirectory = " " };

        // act
        var result = validator.Validate(null, options);

        // assert
        result.Succeeded.ShouldBeFalse();
        (result.Failures ?? []).ShouldContain($"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.ScratchSizeLimitBytes)} must be greater than zero.");
        (result.Failures ?? []).ShouldContain($"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.ScratchDirectory)} must not be blank.");
    }
}
