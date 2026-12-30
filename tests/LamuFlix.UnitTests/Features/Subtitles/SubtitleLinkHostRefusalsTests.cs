using System;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleLinkHostRefusalsTests
{
    [Fact]
    public void TryRecord_FirstWrite_ReturnsTrueAndIsReadable()
    {
        // arrange
        var refusals = new SubtitleLinkHostRefusals();

        // act
        var won = refusals.TryRecord("a.example");

        // assert
        won.ShouldBeTrue();
        refusals.TryGetRefused(out var host).ShouldBeTrue();
        host.ShouldBe("a.example");
    }

    [Fact]
    public void TryRecord_SecondDifferentHost_ReturnsFalseAndKeepsTheFirst()
    {
        // arrange
        var refusals = new SubtitleLinkHostRefusals();
        refusals.TryRecord("a.example");

        // act
        var won = refusals.TryRecord("b.example");

        // assert
        won.ShouldBeFalse();
        refusals.TryGetRefused(out var host);
        host.ShouldBe("a.example");
    }

    [Fact]
    public void TryRecord_ConcurrentWriters_ExactlyOneWinsAndTheWinnerIsStored()
    {
        // arrange
        var refusals = new SubtitleLinkHostRefusals();
        var results = new bool[64];

        // act
        Parallel.For(0, results.Length, i => results[i] = refusals.TryRecord($"host{i}.example"));

        // assert
        results.Count(won => won).ShouldBe(1);
        refusals.TryGetRefused(out var host).ShouldBeTrue();
        host.ShouldBe($"host{Array.IndexOf(results, true)}.example");
    }
}
