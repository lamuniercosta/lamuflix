using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationScoringSurvivorTests
{
    [Fact]
    public void Genres_UnsortedInput_ReturnsOrdinalOrder()
    {
        // arrange
        var features = new MovieFeatures(genres: ["b", "a", "c"]);

        // act
        var genres = RecommendationScoring.Genres(features);

        // assert
        genres.ShouldBe(["a", "b", "c"]);
    }

    [Fact]
    public void Cast_UnsortedInput_ReturnsOrdinalOrder()
    {
        // arrange
        var features = new MovieFeatures(cast: ["b", "a", "c"]);

        // act
        var cast = RecommendationScoring.Cast(features);

        // assert
        cast.ShouldBe(["a", "b", "c"]);
    }

    [Fact]
    public void Directors_UnsortedInput_ReturnsOrdinalOrder()
    {
        // arrange
        var features = new MovieFeatures(directors: ["b", "a", "c"]);

        // act
        var directors = RecommendationScoring.Directors(features);

        // assert
        directors.ShouldBe(["a", "b", "c"]);
    }
}
