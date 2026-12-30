using System;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class SubtitleProviderOptionsTests
{
    [Fact]
    public void Defaults_InventNoGuessedValues()
    {
        // act
        var options = new SubtitleProviderOptions();

        // assert
        options.ApiKey.ShouldBeEmpty();
        options.BaseUrl.ShouldBeEmpty();
        options.UserAgent.ShouldBeEmpty();
        options.DownloadAllowedHosts.ShouldBeEmpty();
        options.MaxDownloadBytes.ShouldBe(0);
        options.RequestTimeout.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Defaults_DownloadLinkHostIsTheProviderWwwHost()
    {
        // act
        var options = new SubtitleProviderOptions();

        // assert
        options.DownloadLinkHost.ShouldBe("www.opensubtitles.com");
    }
}
