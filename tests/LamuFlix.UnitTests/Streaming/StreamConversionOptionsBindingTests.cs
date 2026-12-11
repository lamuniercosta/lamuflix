using System;
using System.Collections.Generic;
using LamuFlix.Core.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamuFlix.UnitTests.Streaming;

public sealed class StreamConversionOptionsBindingTests
{
    [Fact]
    public void Bind_RetiredWholeFileKeysStillInConfiguration_ToleratesLegacyKeys()
    {
        // arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.MaxConcurrentConversions)}"] = "3",
                [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.IdleExpiry)}"] = "00:45:00",
                [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.KeyframeScanTimeout)}"] = "00:07:00",
                [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.ScratchSizeLimitBytes)}"] = "1024",
                [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.ScratchDirectory)}"] = "cache/hls",
                [$"{StreamConversionOptions.SectionName}:ConversionTimeout"] = "00:05:00",
                [$"{StreamConversionOptions.SectionName}:ReattachmentGraceSeconds"] = "1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOptions<StreamConversionOptions>()
            .BindConfiguration(StreamConversionOptions.SectionName);
        using var provider = services.BuildServiceProvider();

        // act
        var options = provider.GetRequiredService<IOptions<StreamConversionOptions>>().Value;

        // assert
        options.MaxConcurrentConversions.ShouldBe(3);
        options.IdleExpiry.ShouldBe(TimeSpan.FromMinutes(45));
        options.KeyframeScanTimeout.ShouldBe(TimeSpan.FromMinutes(7));
        options.ScratchSizeLimitBytes.ShouldBe(1024);
        options.ScratchDirectory.ShouldBe("cache/hls");
    }
}
