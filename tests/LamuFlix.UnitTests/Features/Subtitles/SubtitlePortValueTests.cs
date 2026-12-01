using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitlePortValueTests
{
    [Fact]
    public void Candidates_default_to_blank_provider_binding()
    {
        // act
        var candidate = new SubtitleCandidate(101, "en", 12, false, "Heat.1995.1080p");

        // assert
        candidate.ProviderId.ShouldBeEmpty();
        candidate.FileReference.ShouldBeEmpty();
    }

    [Fact]
    public void Outcome_names_cover_the_off_reason()
    {
        // act + assert
        SubtitleProviderOutcomeNames.Reason(SubtitleProviderReason.Off).ShouldBe("off");
        SubtitleProviderOutcomeNames.State(SubtitleProviderState.Ok).ShouldBe("ok");
    }

    [Fact]
    public void Search_results_default_to_a_blank_provider()
    {
        // act
        var result = new SubtitleSearchResult([], SubtitleQuota.Unknown);

        // assert
        result.ProviderId.ShouldBeEmpty();
    }

    [Fact]
    public void Downloads_default_to_a_blank_provider()
    {
        // act
        var download = new SubtitleDownload([], SubtitleQuota.Unknown);

        // assert
        download.ProviderId.ShouldBeEmpty();
    }

    [Fact]
    public void Searches_default_to_a_blank_provider()
    {
        // act
        var search = new SubtitleSearch("a1b2c3d4e5f60718", 4_000_000, null, ["en"]);

        // assert
        search.ProviderId.ShouldBeEmpty();
        search.Capabilities.ShouldBe(SubtitleSearchCapabilities.None);
    }
}
