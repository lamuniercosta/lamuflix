using System;
using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitlePreparationResultTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Saved_WithoutAMatchedLanguage_Throws(string selectedLanguage)
    {
        // act
        var exception = Should.Throw<ArgumentException>(() => SubtitlePreparationResult.Saved(selectedLanguage));

        // assert
        exception.ParamName.ShouldBe("selectedLanguage");
    }
}
