using System;
using System.IO;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LamuFlix.UnitTests.Streaming;

public sealed class StreamingServiceCollectionExtensionsTests
{
    [Fact]
    public void AddLamuFlixStreaming_RegistersSingletonPortAndStartupValidation()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var services = NewServices(temporary.Path);

        // act
        services.AddLamuFlixStreaming();

        // assert
        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<IStreamConversionService>();
        service.ShouldBeOfType<StreamConversionService>();
        provider.GetRequiredService<IStreamConversionService>().ShouldBeSameAs(service);
        provider.GetServices<IValidateOptions<StreamConversionOptions>>()
            .ShouldContain(validator => validator is StreamConversionOptionsValidator);
    }

    [Fact]
    public void AddLamuFlixStreaming_UsesAssumedDefaultsWithoutFeatureConfiguration()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var services = NewServices(temporary.Path);
        services.AddLamuFlixStreaming();

        // act
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<StreamConversionOptions>>().Value;

        // assert
        options.MaxConcurrentConversions.ShouldBe(2);
        options.IdleExpiry.ShouldBe(TimeSpan.FromMinutes(60));
        options.ScratchSizeLimitBytes.ShouldBe(20L * 1024 * 1024 * 1024);
        options.ScratchDirectory.ShouldBe("cache/stream-conversion");
    }

    [Fact]
    public void AddLamuFlixStreaming_RegistersHlsCleanupHostedService()
    {
        // arrange
        using var temporary = new TemporaryDirectory();
        var services = NewServices(temporary.Path);
        services.AddLamuFlixStreaming();
        services.AddSingleton(TimeProvider.System);

        // act
        using var provider = services.BuildServiceProvider();

        // assert
        provider.GetServices<IHostedService>().ShouldContain(service => service is HlsCleanupService);
    }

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

    [Fact]
    public void StreamConversionOptionsValidator_NullOptions_ThrowsArgumentNull()
    {
        // arrange
        var validator = new StreamConversionOptionsValidator();

        // assert
        // ReSharper disable once NullableWarningSuppressionIsUsed -- Exercise the validator's null contract.
        Should.Throw<ArgumentNullException>(() => validator.Validate(null, null!)).ParamName.ShouldBe("options");
    }

    private static ServiceCollection NewServices(string contentRootPath)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(contentRootPath);
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(environment);
        services.AddLogging();
        services.AddSingleton(Substitute.For<IProcessRunner>());
        services.AddLamuFlixOptions();
        return services;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "lamuflix-streaming-di-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}
