using System;
using LamuFlix.Core.Options;
using Microsoft.Extensions.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class ArchiveSubtitleProviderOptionsValidatorTests
{
    [Fact]
    public void Validate_CompleteArchiveSettings_Succeeds()
    {
        // act
        var result = Validate(Complete());

        // assert
        result.ShouldBe(ValidateOptionsResult.Success);
    }

    [Fact]
    public void Validate_NullOptions_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => new ArchiveSubtitleProviderOptionsValidator().Validate(global::Microsoft.Extensions.Options.Options.DefaultName, null!);

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Validate_DisabledWithOtherwiseInvalidSettings_SucceedsWithoutAnyOutboundShape()
    {
        // arrange
        var options = Complete() with
        {
            Enabled = false,
            BaseUrl = "http://insecure.example.invalid/",
            SearchAllowedHosts = [],
            DownloadAllowedHosts = [" "],
            MaxCompressedArchiveBytes = 0,
            MaxExpandedArchiveBytes = -1,
            MaxArchiveEntries = 0,
            RequestTimeout = TimeSpan.Zero,
        };

        // act
        var result = Validate(options);

        // assert
        result.ShouldBe(ValidateOptionsResult.Success);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Validate_BlankApiKeyWithOtherwiseInvalidSettings_Succeeds(string apiKey)
    {
        // arrange
        var options = Complete() with
        {
            ApiKey = apiKey,
            BaseUrl = "not-a-url",
            SearchAllowedHosts = [],
            DownloadAllowedHosts = [],
            MaxCompressedArchiveBytes = 0,
            MaxExpandedArchiveBytes = 0,
            MaxArchiveEntries = -1,
            RequestTimeout = TimeSpan.Zero,
        };

        // act
        var result = Validate(options);

        // assert
        result.ShouldBe(ValidateOptionsResult.Success);
    }

    [Fact]
    public void Validate_EnabledKeyedInvalidBaseUrl_FailsNamingBaseUrl()
    {
        // act
        var result = Validate(Complete() with { BaseUrl = "http://api.subdl.invalid/v2/" });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.BaseUrl));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Validate_BlankBaseUrl_FailsNamingBaseUrl(string baseUrl)
    {
        // act
        var result = Validate(Complete() with { BaseUrl = baseUrl });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.BaseUrl));
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://api.subdl.invalid/v2/")]
    [InlineData("http://api.subdl.invalid/v2/")]
    public void Validate_NonHttpsBaseUrl_FailsNamingBaseUrlWithoutEchoingTheValue(string baseUrl)
    {
        // act
        var result = Validate(Complete() with { BaseUrl = baseUrl });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.BaseUrl));
        (result.FailureMessage ?? string.Empty).ShouldNotContain(baseUrl);
    }

    [Fact]
    public void Validate_InvalidBaseUrl_ReportsTheAbsoluteHttpsRequirement()
    {
        // act
        var result = Validate(Complete() with { BaseUrl = "http://api.subdl.invalid/v2/" });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(
            "Subtitles:SubDl:BaseUrl must be an absolute https URL.");
    }

    [Fact]
    public void Validate_UnparsableBaseUrl_SkipsHostMembershipChecks()
    {
        // act
        var result = Validate(Complete() with { BaseUrl = "not a url" });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain("Subtitles:SubDl:BaseUrl");
        string.Join("; ", result.Failures).ShouldNotContain("must be listed in");
    }

    [Fact]
    public void Validate_BaseUrlHostMissingFromSearchHosts_FailsNamingBothSettings()
    {
        // act
        var result = Validate(Complete() with { SearchAllowedHosts = ["other.example.invalid"] });

        // assert
        result.Failed.ShouldBeTrue();
        var message = string.Join("; ", result.Failures);
        message.ShouldContain("Subtitles:SubDl:BaseUrl host must be listed in");
        message.ShouldContain(nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts));
    }

    [Fact]
    public void Validate_BaseUrlHostMissingFromDownloadHosts_FailsNamingBothSettings()
    {
        // act
        var result = Validate(Complete() with { DownloadAllowedHosts = ["other.example.invalid"] });

        // assert
        result.Failed.ShouldBeTrue();
        var message = string.Join("; ", result.Failures);
        message.ShouldContain("Subtitles:SubDl:BaseUrl host must be listed in");
        message.ShouldContain(nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts));
    }

    [Fact]
    public void Validate_EmptySearchHosts_FailsNamingSearchAllowedHosts()
    {
        // act
        var result = Validate(Complete() with { SearchAllowedHosts = [] });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts));
    }

    [Fact]
    public void Validate_EmptyDownloadHosts_FailsNamingDownloadAllowedHosts()
    {
        // act
        var result = Validate(Complete() with { DownloadAllowedHosts = [] });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts));
    }

    [Fact]
    public void Validate_EmptyHosts_ReportsTheHostRequirement()
    {
        // act
        var result = Validate(Complete() with { SearchAllowedHosts = [] });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(
            "Subtitles:SubDl:SearchAllowedHosts must list at least one host.");
    }

    [Fact]
    public void Validate_BlankSearchHostEntry_FailsNamingTheOffendingIndex()
    {
        // act
        var result = Validate(Complete() with { SearchAllowedHosts = ["api.subdl.invalid", ""] });

        // assert
        ShouldFailNaming(result, $"{nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts)}[1]");
    }

    [Theory]
    [InlineData("https://api.subdl.invalid")]
    [InlineData("api.subdl.invalid:443")]
    [InlineData("user@api.subdl.invalid")]
    [InlineData("api.subdl.invalid/path")]
    [InlineData("api.subdl.invalid.")]
    public void Validate_NonBareDownloadHostEntry_FailsNamingTheOffendingIndex(string host)
    {
        // arrange
        var options = Complete() with { DownloadAllowedHosts = [host, "dl.subdl.invalid"] };

        // act
        var result = Validate(options);

        // assert
        ShouldFailNaming(result, $"{nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts)}[0]");
    }

    [Fact]
    public void Validate_NonBareHostEntry_ReportsTheBareHostRule()
    {
        // act
        var result = Validate(Complete() with { SearchAllowedHosts = ["api.subdl.invalid:443"] });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(
            "Subtitles:SubDl:SearchAllowedHosts[0] must be a bare host name.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_NonPositiveMaxCompressedArchiveBytes_FailsNamingTheBound(long bound)
    {
        // act
        var result = Validate(Complete() with { MaxCompressedArchiveBytes = bound });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.MaxCompressedArchiveBytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_NonPositiveMaxExpandedArchiveBytes_FailsNamingTheBound(long bound)
    {
        // act
        var result = Validate(Complete() with { MaxExpandedArchiveBytes = bound });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.MaxExpandedArchiveBytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_NonPositiveMaxArchiveEntries_FailsNamingTheBound(int bound)
    {
        // act
        var result = Validate(Complete() with { MaxArchiveEntries = bound });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.MaxArchiveEntries));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_NonPositiveRequestTimeout_FailsNamingRequestTimeout(long ticks)
    {
        // act
        var result = Validate(Complete() with { RequestTimeout = TimeSpan.FromTicks(ticks) });

        // assert
        ShouldFailNaming(result, nameof(ArchiveSubtitleProviderOptions.RequestTimeout));
    }

    [Fact]
    public void Validate_NonPositiveBounds_ReportsThePositiveRequirement()
    {
        // act
        var result = Validate(Complete() with { MaxCompressedArchiveBytes = 0 });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(
            "Subtitles:SubDl:MaxCompressedArchiveBytes must be greater than zero.");
    }

    [Fact]
    public void Validate_NonPositiveRequestTimeout_ReportsThePositiveRequirement()
    {
        // act
        var result = Validate(Complete() with { RequestTimeout = TimeSpan.Zero });

        // assert
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(
            "Subtitles:SubDl:RequestTimeout must be greater than zero.");
    }

    [Fact]
    public void Defaults_EnableTheProviderWithBlankCredentialsAndUnsetBounds()
    {
        // act
        var options = new ArchiveSubtitleProviderOptions();

        // assert
        options.Enabled.ShouldBeTrue();
        options.ApiKey.ShouldBe(string.Empty);
        options.BaseUrl.ShouldBe(string.Empty);
        options.SearchAllowedHosts.ShouldBeEmpty();
        options.DownloadAllowedHosts.ShouldBeEmpty();
        options.MaxCompressedArchiveBytes.ShouldBe(0);
        options.MaxExpandedArchiveBytes.ShouldBe(0);
        options.MaxArchiveEntries.ShouldBe(0);
        options.RequestTimeout.ShouldBe(TimeSpan.Zero);
    }

    private static ArchiveSubtitleProviderOptions Complete() => new()
    {
        ApiKey = "not-a-real-key",
        BaseUrl = "https://api.subdl.invalid/v2/",
        SearchAllowedHosts = ["api.subdl.invalid"],
        DownloadAllowedHosts = ["api.subdl.invalid", "dl.subdl.invalid"],
        MaxCompressedArchiveBytes = 8388608,
        MaxExpandedArchiveBytes = 33554432,
        MaxArchiveEntries = 128,
        RequestTimeout = TimeSpan.FromSeconds(15),
    };

    private static ValidateOptionsResult Validate(ArchiveSubtitleProviderOptions options) =>
        new ArchiveSubtitleProviderOptionsValidator().Validate(global::Microsoft.Extensions.Options.Options.DefaultName, options);

    private static void ShouldFailNaming(ValidateOptionsResult result, string memberName)
    {
        result.Failed.ShouldBeTrue();
        string.Join("; ", result.Failures).ShouldContain(memberName);
    }
}
