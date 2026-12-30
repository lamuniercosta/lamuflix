using System;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class SubtitlesOptionsTests
{
    [Fact]
    public void Defaults_KeepAcquisitionDisabledAndPreferencesEmpty()
    {
        // act
        var options = new SubtitlesOptions();

        // assert
        options.SaveEnabled.ShouldBeFalse();
        options.PreferredLanguages.ShouldBeEmpty();
        options.CandidateTokenTtl.ShouldBe(SubtitlesOptions.DefaultCandidateTokenTtl);
        options.CandidateStoreMaxEntries.ShouldBe(1000);
        options.MaxSubtitleDownloadBytes.ShouldBe(2 * 1024 * 1024);
        options.MaxSubtitlePublicationAttempts.ShouldBe(10_000);
    }

    [Fact]
    public void Defaults_CandidateTokenTtlIsFivePositiveMinutes()
    {
        // act
        var options = new SubtitlesOptions();

        // assert
        options.CandidateTokenTtl.ShouldBe(TimeSpan.FromMinutes(5));
        options.CandidateTokenTtl.ShouldBeGreaterThan(TimeSpan.Zero);
    }
}
