using System;
using System.Collections.Generic;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class MovieFeaturesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);


    [Fact]
    public void Constructor_CaseVariedMembers_UseOrdinalIgnoreCaseMembership()
    {
        // act
        var features = new MovieFeatures(genres: new[] { "Drama" });

        // assert
        features.Genres.Contains("DRAMA").ShouldBeTrue();
        features.Genres.Contains("drama").ShouldBeTrue();
    }

    [Fact]
    public void Constructor_CaseEquivalentDuplicates_CollapseToSingleMemberRegardlessOfOrder()
    {
        // act
        var features = new MovieFeatures(genres: new[] { "Drama", "drama", "DRAMA" });

        // assert
        features.Genres.Count.ShouldBe(1);
    }

    [Fact]
    public void Constructor_BlankAndSpacedText_IsKeptWithoutTrimmingOrCaseRewrite()
    {
        // act
        var features = new MovieFeatures(genres: new[] { "", "  Drama  " });

        // assert
        features.Genres.Count.ShouldBe(2);
        features.Genres.ShouldContain("");
        features.Genres.ShouldContain("  Drama  ");
        features.Genres.ShouldNotContain("Drama");
    }



    [Fact]
    public void Constructor_GenresSourceMutatedAfterConstruction_DoesNotChangeSet()
    {
        // arrange
        var genres = new List<string> { "Drama" };

        // act
        var features = new MovieFeatures(genres: genres);
        genres.Add("Comedy");

        // assert
        features.Genres.Count.ShouldBe(1);
        features.Genres.ShouldContain("Drama");
        features.Genres.ShouldNotContain("Comedy");
    }


    [Fact]
    public void Equality_IndependentlyConstructedEquivalentValues_AreEqualWithEqualHash()
    {
        // arrange
        var left = CreateBaseline();
        var right = new MovieFeatures(
            genres: new[] { "sci-fi", "DRAMA" },
            directors: new[] { "DIRECTOR A" },
            writers: new[] { "writer a" },
            cast: new[] { "actor b", "ACTOR A" },
            releaseYear: new ReleaseYear(2016, Now),
            runtime: new Runtime(116),
            imdbRating: new ImdbRating(8.0m),
            metaScore: 94,
            fullPlot: "A linguist works with the military.",
            keywords: new[] { 2, 1 },
            collectionId: 600);

        // act & assert
        left.ShouldBe(right);
        right.ShouldBe(left);
        left.GetHashCode().ShouldBe(right.GetHashCode());
    }


    [Theory]
    [InlineData(nameof(MovieFeatures.Genres))]
    [InlineData(nameof(MovieFeatures.Directors))]
    [InlineData(nameof(MovieFeatures.Writers))]
    [InlineData(nameof(MovieFeatures.Cast))]
    [InlineData(nameof(MovieFeatures.ReleaseYear))]
    [InlineData(nameof(MovieFeatures.Runtime))]
    [InlineData(nameof(MovieFeatures.ImdbRating))]
    [InlineData(nameof(MovieFeatures.MetaScore))]
    [InlineData(nameof(MovieFeatures.FullPlot))]
    [InlineData(nameof(MovieFeatures.Keywords))]
    [InlineData(nameof(MovieFeatures.CollectionId))]
    public void Equality_EachOfElevenFieldsChanged_AreNotEqual(string changedField)
    {
        // arrange
        var baseline = CreateBaseline();
        var changed = ChangeField(baseline, changedField);

        // act & assert
        changed.ShouldNotBe(baseline);
        baseline.ShouldNotBe(changed);
    }




    [Fact]
    public void Constructor_KeywordSourceMutatedAfterConstruction_DoesNotChangeSet()
    {
        // arrange
        var keywords = new List<int> { 1 };

        // act
        var features = new MovieFeatures(keywords: keywords);
        keywords.Add(2);

        // assert
        features.Keywords.Count.ShouldBe(1);
        features.Keywords.ShouldContain(1);
        features.Keywords.ShouldNotContain(2);
    }



    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public void Constructor_NonPositiveCollectionId_ThrowsArgumentOutOfRangeException(int collectionId)
    {
        // act
        var thrown = Should.Throw<ArgumentOutOfRangeException>(() => new MovieFeatures(collectionId: collectionId));

        // assert
        thrown.ParamName.ShouldBe("collectionId");
    }

    [Fact]
    public void Equality_EquivalentKeywordSetsInDifferentOrder_AreEqualWithEqualHash()
    {
        // arrange
        var left = new MovieFeatures(keywords: new[] { 1, 2, 3 }, collectionId: 10);
        var right = new MovieFeatures(keywords: new[] { 3, 1, 2 }, collectionId: 10);

        // act & assert
        left.ShouldBe(right);
        right.ShouldBe(left);
        left.GetHashCode().ShouldBe(right.GetHashCode());
    }


    private static MovieFeatures CreateBaseline() =>
        new(
            genres: new[] { "Drama", "Sci-Fi" },
            directors: new[] { "Director A" },
            writers: new[] { "Writer A" },
            cast: new[] { "Actor A", "Actor B" },
            releaseYear: new ReleaseYear(2016, Now),
            runtime: new Runtime(116),
            imdbRating: new ImdbRating(8.0m),
            metaScore: 94,
            fullPlot: "A linguist works with the military.",
            keywords: new[] { 1, 2 },
            collectionId: 600);

    private static MovieFeatures ChangeField(MovieFeatures baseline, string field) =>
        field switch
        {
            nameof(MovieFeatures.Genres) => Copy(baseline, genres: new[] { "Comedy" }),
            nameof(MovieFeatures.Directors) => Copy(baseline, directors: new[] { "Director B" }),
            nameof(MovieFeatures.Writers) => Copy(baseline, writers: new[] { "Writer B" }),
            nameof(MovieFeatures.Cast) => Copy(baseline, cast: new[] { "Actor B" }),
            nameof(MovieFeatures.ReleaseYear) => Copy(baseline, releaseYear: new ReleaseYear(2017, Now)),
            nameof(MovieFeatures.Runtime) => Copy(baseline, runtime: new Runtime(117)),
            nameof(MovieFeatures.ImdbRating) => Copy(baseline, imdbRating: new ImdbRating(8.1m)),
            nameof(MovieFeatures.MetaScore) => Copy(baseline, metaScore: 95),
            nameof(MovieFeatures.FullPlot) => Copy(baseline, fullPlot: "Another plot."),
            nameof(MovieFeatures.Keywords) => Copy(baseline, keywords: new[] { 9 }),
            nameof(MovieFeatures.CollectionId) => Copy(baseline, collectionId: 601),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field."),
        };


    private static MovieFeatures Copy(
        MovieFeatures baseline,
        IEnumerable<string>? genres = null,
        IEnumerable<string>? directors = null,
        IEnumerable<string>? writers = null,
        IEnumerable<string>? cast = null,
        ReleaseYear? releaseYear = null,
        Runtime? runtime = null,
        ImdbRating? imdbRating = null,
        int? metaScore = null,
        string? fullPlot = null,
        IEnumerable<int>? keywords = null,
        int? collectionId = null) =>
        new(
            Or(genres, baseline.Genres),
            Or(directors, baseline.Directors),
            Or(writers, baseline.Writers),
            Or(cast, baseline.Cast),
            Or(releaseYear, baseline.ReleaseYear),
            Or(runtime, baseline.Runtime),
            Or(imdbRating, baseline.ImdbRating),
            OrValue(metaScore, baseline.MetaScore),
            Or(fullPlot, baseline.FullPlot),
            Or(keywords, baseline.Keywords),
            OrValue(collectionId, baseline.CollectionId));

    private static T? Or<T>(T? value, T? fallback) where T : class => value ?? fallback;

    private static T? OrValue<T>(T? value, T? fallback) where T : struct => value ?? fallback;
}
