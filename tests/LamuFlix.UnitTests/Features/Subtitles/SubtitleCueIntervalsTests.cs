using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleCueIntervalsTests
{
    [Fact]
    public void Read_CommaAndDotTimestamps_ReturnsSortedIntervals()
    {
        // arrange
        const string text =
            "2\n00:00:05.500 --> 00:00:07.000\nSecond cue\n\n" +
            "1\n00:00:01,000 --> 00:00:02,250\nFirst cue\n";

        // act
        var intervals = SubtitleCueIntervals.Read(text);

        // assert
        intervals.ShouldBe(
        [
            new SubtitleCueInterval(1000, 2250),
            new SubtitleCueInterval(5500, 7000),
        ]);
    }

    [Fact]
    public void Read_BracketedAndMusicCues_AreSkipped()
    {
        // arrange
        const string text =
            "1\n00:00:01,000 --> 00:00:02,000\n[door closes]\n\n" +
            "2\n00:00:03,000 --> 00:00:04,000\n(singing)\n\n" +
            "3\n00:00:05,000 --> 00:00:06,000\n♪ la la ♪\n\n" +
            "4\n00:00:07,000 --> 00:00:08,000\n#theme song#\n\n" +
            "5\n00:00:09,000 --> 00:00:10,000\nReal dialogue\n";

        // act
        var intervals = SubtitleCueIntervals.Read(text);

        // assert
        intervals.ShouldBe([new SubtitleCueInterval(9000, 10000)]);
    }

    [Fact]
    public void Read_BadBlocks_AreSkippedWithoutThrowing()
    {
        // arrange
        const string text =
            "not a cue at all\n\n" +
            "1\n00:00:02,000 --> 00:00:01,000\nBackwards\n\n" +
            "2\n00:00:xx,000 --> 00:00:03,000\nBroken start\n\n" +
            "3\n00:00:04,000 --> 00:00:05,000\nGood one\n";

        // act
        var intervals = SubtitleCueIntervals.Read(text);

        // assert
        intervals.ShouldBe([new SubtitleCueInterval(4000, 5000)]);
    }

    [Fact]
    public void Read_EmptyText_ReturnsNoIntervals()
    {
        // arrange
        const string text = "";

        // act
        var intervals = SubtitleCueIntervals.Read(text);

        // assert
        intervals.ShouldBeEmpty();
    }

    [Fact]
    public void Read_CueTextAfterBracketedPrefix_IsKept()
    {
        // arrange
        const string text = "1\n00:00:01,000 --> 00:00:02,000\n[whispering] Hello there\n";

        // act
        var intervals = SubtitleCueIntervals.Read(text);

        // assert
        intervals.ShouldBe([new SubtitleCueInterval(1000, 2000)]);
    }
}
