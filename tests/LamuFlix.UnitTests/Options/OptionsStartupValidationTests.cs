using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Options;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class OptionsStartupValidationTests
{
    [Fact]
    public void MissingRootPath_FailsValidation()
    {
        var exception = Validate(ValidRequired(rootPath: ""));

        exception.Message.ShouldContain(nameof(LibraryOptions.RootPath));
    }

    [Fact]
    public void MissingApiKey_FailsValidation()
    {
        var exception = Validate(ValidRequired(apiKey: ""));

        exception.Message.ShouldContain(nameof(OmdbOptions.ApiKey));
    }

    [Fact]
    public void MissingBaseUrl_FailsValidation()
    {
        var exception = Validate(ValidRequired(baseUrl: ""));

        exception.Message.ShouldContain(nameof(OmdbOptions.BaseUrl));
    }

    [Fact]
    public void InvalidBaseUrl_FailsValidation()
    {
        var exception = Validate(ValidRequired(baseUrl: "not-a-url"));

        exception.Message.ShouldContain(nameof(OmdbOptions.BaseUrl));
    }

    [Fact]
    public void AbsoluteHttpsBaseUrl_PassesValidation()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<OmdbOptions>>().Value.BaseUrl.ShouldBe("https://www.omdbapi.com/");
    }

    [Fact]
    public void NonLoopbackHttpBaseUrl_FailsWithoutRevealingCredentials()
    {
        const string secret = "super-secret";
        const string baseUrl = "http://example.com/?apikey=super-secret";
        var exception = Validate(ValidRequired(apiKey: secret, baseUrl: baseUrl));

        exception.Message.ShouldContain(nameof(OmdbOptions.BaseUrl));
        exception.Message.ShouldNotContain(secret);
        exception.Message.ShouldNotContain(baseUrl);
    }

    [Fact]
    public void LoopbackHttpBaseUrl_PassesValidation()
    {
        const string baseUrl = "http://localhost:8080";
        using var provider = Build(ValidRequired(baseUrl: baseUrl));

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<OmdbOptions>>().Value.BaseUrl.ShouldBe(baseUrl);
    }

    [Fact]
    public void LoopbackIpHttpBaseUrl_PassesValidation()
    {
        const string baseUrl = "http://127.0.0.1:8080";
        using var provider = Build(ValidRequired(baseUrl: baseUrl));

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<OmdbOptions>>().Value.BaseUrl.ShouldBe(baseUrl);
    }

    [Fact]
    public void UnsupportedSchemeBaseUrl_FailsWithoutRevealingTheUrl()
    {
        const string baseUrl = "ftp://localhost/metadata";
        var exception = Validate(ValidRequired(baseUrl: baseUrl));

        exception.Message.ShouldContain(nameof(OmdbOptions.BaseUrl));
        exception.Message.ShouldNotContain(baseUrl);
    }

    [Fact]
    public void InvalidTmdbBaseUrl_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "not-a-url";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(TmdbOptions.BaseUrl));
    }

    [Fact]
    public void NonLoopbackHttpTmdbBaseUrl_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "http://example.com/3/";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(TmdbOptions.BaseUrl));
    }

    [Fact]
    public void TmdbDefaults_BindAndPassWithoutAnApiKey()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<TmdbOptions>>().Value;
        options.Enabled.ShouldBeFalse();
        options.BaseUrl.ShouldBe("https://api.themoviedb.org/3/");
        options.ApiKey.ShouldBe(string.Empty);
    }

    [Fact]
    public void ConfiguredTmdbValues_BindThroughTheStartupPath()
    {
        var values = ValidRequired();
        values[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = "true";
        values[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "http://127.0.0.1:8080/3/";
        values[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = "not-a-real-key";
        using var provider = Build(values);

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<TmdbOptions>>().Value;
        options.Enabled.ShouldBeTrue();
        options.BaseUrl.ShouldBe("http://127.0.0.1:8080/3/");
        options.ApiKey.ShouldBe("not-a-real-key");
    }

    [Fact]
    public void MissingOmdbDailyLimit_LeavesAllowanceDisabledAndHostUp()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<OmdbQuotaOptions>>().Value;
        options.DailyLimit.ShouldBe(0);
        options.IsEnabled.ShouldBeFalse();
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2147483647", int.MaxValue)]
    public void PositiveOmdbDailyLimit_BindsBeforeStartup(string raw, int expected)
    {
        var values = ValidRequired();
        values[$"{OmdbQuotaOptions.SectionName}:{nameof(OmdbQuotaOptions.DailyLimit)}"] = raw;
        using var provider = Build(values);

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<OmdbQuotaOptions>>().Value;
        options.DailyLimit.ShouldBe(expected);
        options.IsEnabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("not-a-number")]
    [InlineData("2147483648")]
    [InlineData("1.5")]
    [InlineData(" 5")]
    public void UnusableOmdbDailyLimit_DisablesAllowanceWithoutFailingStartup(string raw)
    {
        var values = ValidRequired();
        values[$"{OmdbQuotaOptions.SectionName}:{nameof(OmdbQuotaOptions.DailyLimit)}"] = raw;
        using var provider = Build(values);

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<OmdbQuotaOptions>>().Value;
        options.DailyLimit.ShouldBe(0);
        options.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public void MissingHostName_FailsValidation()
    {
        var exception = Validate(ValidRequired(hostName: ""));

        exception.Message.ShouldContain(nameof(RabbitMqOptions.HostName));
    }

    [Fact]
    public void ZeroMaxAttempts_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.MaxAttempts)}"] = "0";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(EnrichmentOptions.MaxAttempts));
    }

    [Fact]
    public void RequiredConfig_PassesAndKeepsEnrichmentDefault()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<EnrichmentOptions>>().Value.MaxAttempts.ShouldBe(3);
        provider.GetRequiredService<IOptions<FeatureOptions>>().Value.LocalPlay.ShouldBeTrue();
    }

    [Fact]
    public void InvalidOllamaEndpoint_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{OllamaOptions.SectionName}:{nameof(OllamaOptions.Endpoint)}"] = "ftp://localhost:11434/";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(OllamaOptions.Endpoint));
    }

    [Fact]
    public void ZeroOllamaMaxRetryAttempts_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.MaxRetryAttempts)}"] = "0";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(OllamaResilienceOptions.MaxRetryAttempts));
    }

    [Fact]
    public void ZeroMetadataProviderMaxRetryAttempts_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.MaxRetryAttempts)}"] = "0";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(MetadataProviderResilienceOptions.MaxRetryAttempts));
    }

    [Fact]
    public void ThumbnailsDefaults_BindDisabledWithApprovedValues()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = provider.GetRequiredService<IOptions<ThumbnailOptions>>().Value;
        options.Enabled.ShouldBeFalse();
        options.FfmpegPath.ShouldBe("ffmpeg");
        options.CacheDirectory.ShouldBe("cache/thumbnails");
        options.MaxWidth.ShouldBe(320);
        options.ProcessTimeoutSeconds.ShouldBe(30);
    }

    [Fact]
    public void ThumbnailsDisabledWithBlankPathsAndZeroBounds_PassesValidation()
    {
        var values = ValidRequired();
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.Enabled)}"] = "false";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.FfmpegPath)}"] = " ";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.CacheDirectory)}"] = string.Empty;
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.MaxWidth)}"] = "0";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.ProcessTimeoutSeconds)}"] = "0";

        using var provider = Build(values);

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<ThumbnailOptions>>().Value.Enabled.ShouldBeFalse();
    }

    [Fact]
    public void ThumbnailsEnabledWithBlankFfmpegPath_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.Enabled)}"] = "true";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.FfmpegPath)}"] = " ";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(ThumbnailOptions.FfmpegPath));
    }

    [Fact]
    public void ThumbnailsEnabledWithZeroMaxWidth_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.Enabled)}"] = "true";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.MaxWidth)}"] = "0";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(ThumbnailOptions.MaxWidth));
    }

    [Fact]
    public void ThumbnailsEnabledWithZeroProcessTimeout_FailsValidation()
    {
        var values = ValidRequired();
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.Enabled)}"] = "true";
        values[$"{ThumbnailOptions.SectionName}:{nameof(ThumbnailOptions.ProcessTimeoutSeconds)}"] = "0";

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(ThumbnailOptions.ProcessTimeoutSeconds));
    }

    [Fact]
    public void LibraryOptions_MaxConcurrency_DefaultBindsToFourAndPassesValidation()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<LibraryOptions>>().Value.MaxConcurrency.ShouldBe(4);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void LibraryOptions_MaxConcurrency_ZeroOrNegativeInteger_FailsRangeStartupValidation(
        string maxConcurrency)
    {
        var values = ValidRequired();
        values[$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.MaxConcurrency)}"] = maxConcurrency;

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(LibraryOptions.MaxConcurrency));
    }

    [Theory]
    [InlineData("2.5")]
    [InlineData("four")]
    public void LibraryOptions_MaxConcurrency_FractionalOrNonNumericConfiguration_FailsBinder(
        string maxConcurrency)
    {
        var values = ValidRequired();
        values[$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.MaxConcurrency)}"] = maxConcurrency;
        using var provider = Build(values);

        var exception = Should.Throw<InvalidOperationException>(
            () => provider.GetRequiredService<IOptions<LibraryOptions>>().Value);

        exception.ShouldNotBeOfType<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(LibraryOptions.MaxConcurrency));
    }

    [Fact]
    public void MissingOutsideLibraryVisitLifetime_BindsTheValidFifteenMinuteDefault()
    {
        using var provider = Build(ValidRequired());

        foreach (var validator in provider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        provider.GetRequiredService<IOptions<RecommendationOptions>>().Value
            .OutsideLibraryVisitLifetime.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    [InlineData("10675199.02:48:05.4775807")]
    public void OutsideLibraryVisitLifetime_ZeroNegativeOrMaxValue_FailsStartupValidation(string raw)
    {
        var values = ValidRequired();
        values[$"{RecommendationOptions.SectionName}:{nameof(RecommendationOptions.OutsideLibraryVisitLifetime)}"] = raw;

        var exception = Validate(values);

        exception.Message.ShouldContain(nameof(RecommendationOptions.OutsideLibraryVisitLifetime));
    }

    private static OptionsValidationException Validate(Dictionary<string, string?> values)
    {
        using var provider = Build(values);
        var validators = provider.GetServices<IStartupValidator>().ToArray();
        validators.ShouldNotBeEmpty();
        return Should.Throw<OptionsValidationException>(() =>
        {
            foreach (var validator in validators)
            {
                validator.Validate();
            }
        });
    }

    private static ServiceProvider Build(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLamuFlixOptions();
        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string?> ValidRequired(
        string rootPath = @"C:\library",
        string apiKey = "test-key",
        string baseUrl = "https://www.omdbapi.com/",
        string hostName = "localhost") =>
        new()
        {
            [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = rootPath,
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.ApiKey)}"] = apiKey,
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}"] = baseUrl,
            [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.HostName)}"] = hostName,
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.ClaimLease)}"] = "00:05:00",
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.SweepInterval)}"] = "00:01:00",
            [$"{FeatureOptions.SectionName}:{nameof(FeatureOptions.LocalPlay)}"] = "true",
        };
}
