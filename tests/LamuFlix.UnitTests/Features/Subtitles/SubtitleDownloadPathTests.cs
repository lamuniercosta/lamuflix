using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleDownloadPathTests
{
    [Theory]
    [InlineData(@"Subs\Film-en.srt", "Subs/Film-en.srt")]
    [InlineData(@"Subs/Film-en.srt", "Subs/Film-en.srt")]
    [InlineData(@"Film-en.srt", "Film-en.srt")]
    [InlineData(@"Subs\Éñ\FILM-en.srt", "Subs/Éñ/FILM-en.srt")]
    public void Canonicalize_MapsSeparatorsAndPreservesSegmentsCasingAndUnicode(string input, string expected) =>
        SubtitleDownloadPath.Canonicalize(input).ShouldBe(expected);

    [Fact]
    public void Canonicalize_KeepsAdjacentAndSubsPathsDistinct() =>
        SubtitleDownloadPath.Canonicalize(@"Film-en.srt")
            .ShouldNotBe(SubtitleDownloadPath.Canonicalize(@"Subs\Film-en.srt"));
}
