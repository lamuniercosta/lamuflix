using System.Linq;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowKindTests
{
    [Fact]
    public void Kind_TwelveMembers_HaveExactWireNames()
    {
        // arrange / act
        var names = RecommendationRowKind.List.Select(kind => kind.Name).ToList();

        // assert
        names.ShouldBe(
        [
            "series",
            "becauseYouLiked",
            "recent",
            "short",
            "genreToWatch",
            "highlyRated",
            "romcomsLoved",
            "genreLoved",
            "director",
            "actor",
            "highestRated",
            "decadeLoved",
        ], ignoreOrder: true);
        RecommendationRowKind.Series.Name.ShouldBe("series");
        RecommendationRowKind.BecauseYouLiked.Name.ShouldBe("becauseYouLiked");
        RecommendationRowKind.DecadeLoved.Name.ShouldBe("decadeLoved");
        RecommendationRowKind.List.Count.ShouldBe(12);
        RecommendationRowKind.List.ShouldAllBe(kind => kind.Value == kind.Name);
    }

    [Fact]
    public void CandidateRow_WithSubject_KeyIncludesSubjectId()
    {
        // arrange
        var row = new RecommendationCandidateRow(
            RecommendationRowKind.BecauseYouLiked,
            new RecommendationRowSubject(123, "Seed"),
            null,
            []);

        // act / assert
        row.Key.ShouldBe("becauseYouLiked:123");
    }

    [Fact]
    public void CandidateRow_WithoutSubject_KeyIsKindNameOnly()
    {
        // arrange
        var row = new RecommendationCandidateRow(
            RecommendationRowKind.Series,
            null,
            null,
            []);

        // act / assert
        row.Key.ShouldBe("series");
    }

    [Fact]
    public void DecadeRow_KeyUsesDecadeSubjectId()
    {
        // arrange
        var row = new RecommendationCandidateRow(
            RecommendationRowKind.DecadeLoved,
            new RecommendationRowSubject(1990, "1990"),
            null,
            []);

        // act / assert
        row.Key.ShouldBe("decadeLoved:1990");
    }
}
