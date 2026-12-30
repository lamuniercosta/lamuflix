using FsCheck.Xunit;
using LamuFlix.Core.Options;
using Microsoft.Extensions.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class ThumbnailOptionsValidatorPropertyTests
{
    private readonly ThumbnailOptionsValidator validator = new();

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Validate_Disabled_AlwaysSucceeds(int maxWidth, int processTimeoutSeconds, bool blankPaths)
    {
        // arrange
        var options = new ThumbnailOptions
        {
            Enabled = false,
            FfmpegPath = blankPaths ? " " : "ffmpeg",
            CacheDirectory = blankPaths ? string.Empty : "cache/thumbnails",
            MaxWidth = maxWidth,
            ProcessTimeoutSeconds = processTimeoutSeconds,
        };

        // act
        var result = validator.Validate(null, options);

        // assert
        return result == ValidateOptionsResult.Success;
    }
}
