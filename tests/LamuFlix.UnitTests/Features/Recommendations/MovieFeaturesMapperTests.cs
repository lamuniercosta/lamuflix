using System;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class MovieFeaturesMapperTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void From_FullMetadata_MapsAllNineFields()
    {
        // arrange
        var metadata = new MovieMetadata(
            "Metadata title",
            synopsis: "A linguist works with the military.",
            releaseYear: new ReleaseYear(2016, Now),
            runtime: new Runtime(116),
            imdbRating: new ImdbRating(8.0m),
            metaScore: 94,
            directors: new[] { "Director A", "Director B" },
            actors: new[] { "Actor A", "Actor B" },
            genres: new[] { "Drama", "Sci-Fi" },
            writers: new[] { "Writer A" },
            collectionId: 42,
            collectionName: "Collection");
        var movie = CreateMovie(metadata);

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Genres.ShouldBe(["Drama", "Sci-Fi"], ignoreOrder: true);
        features.Directors.ShouldBe(["Director A", "Director B"], ignoreOrder: true);
        features.Writers.ShouldBe(["Writer A"]);
        features.Cast.ShouldBe(["Actor A", "Actor B"], ignoreOrder: true);
        features.ReleaseYear.ShouldBe(new ReleaseYear(2016, Now));
        features.Runtime.ShouldBe(new Runtime(116));
        features.ImdbRating.ShouldBe(new ImdbRating(8.0m));
        features.MetaScore.ShouldBe(94);
        features.FullPlot.ShouldBe("A linguist works with the military.");
        features.CollectionId.ShouldBe(42);
    }

    [Theory]
    [InlineData((short)0)]
    [InlineData((short)100)]
    [InlineData(null)]
    public void From_PersistedMetaScore_MapsToNullableInt(short? metaScore)
    {
        // arrange
        var movie = CreateMovie(new MovieMetadata("Title", metaScore: metaScore));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        // ReSharper disable once RedundantCast // the cast widens short? to int? before boxing so ShouldBe compares equal numeric types.
        features.MetaScore.ShouldBe((int?)metaScore);
    }

    [Fact]
    public void From_NullMetadata_YieldsFourEmptySetsAndFiveNullScalars()
    {
        // arrange
        var movie = Movie.Rehydrate(
            new MovieId(1),
            "Persisted title",
            new LibraryPath("C:/library/persisted.mkv"),
            new MediaFormat("mkv"),
            false,
            null,
            EnrichmentStatus.Pending,
            null,
            0,
            null,
            null,
            parsedReleaseYear: new ReleaseYear(2014, Now));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Genres.ShouldBeEmpty();
        features.Directors.ShouldBeEmpty();
        features.Writers.ShouldBeEmpty();
        features.Cast.ShouldBeEmpty();
        features.Genres.KeyComparer.ShouldBe(StringComparer.OrdinalIgnoreCase);
        features.Directors.KeyComparer.ShouldBe(StringComparer.OrdinalIgnoreCase);
        features.Writers.KeyComparer.ShouldBe(StringComparer.OrdinalIgnoreCase);
        features.Cast.KeyComparer.ShouldBe(StringComparer.OrdinalIgnoreCase);
        features.ReleaseYear.ShouldBeNull();
        features.Runtime.ShouldBeNull();
        features.ImdbRating.ShouldBeNull();
        features.MetaScore.ShouldBeNull();
        features.FullPlot.ShouldBeNull();
    }

    [Fact]
    public void From_IncludesKeywordNamesCollectionNameAndOptionalPlotEmbedding()
    {
        var metadata = new MovieMetadata(
            "Title",
            collectionId: 7,
            collectionName: "Collection",
            signals: new MovieSignalSnapshot(
                keywordAvailability: SignalAvailability.Available,
                keywords: [new MovieKeyword(42, "Heist")],
                collectionAvailability: SignalAvailability.Available));

        var features = MovieFeaturesMapper.From(CreateMovie(metadata), includeSignals: true, plotEmbedding: [0.25f, 0.75f]);

        features.KeywordNames.ShouldBe(["Heist"]);
        features.CollectionName.ShouldBe("Collection");
        features.PlotEmbedding.ShouldBe([0.25f, 0.75f]);
    }

    [Fact]
    public void From_GenresWithNullElement_KeepsNullMember()
    {
        // arrange
        var movie = CreateMovie(new MovieMetadata("Title", genres: new[] { "Drama", NullElement() }));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Genres.Count.ShouldBe(2);
        features.Genres.Any(IsNull).ShouldBeTrue();
    }

    [Fact]
    public void From_GenresWithRepeatedNullElements_CollapsesToSingleNullMember()
    {
        // arrange
        var movie = CreateMovie(new MovieMetadata("Title", genres: new[] { NullElement(), NullElement(), "Drama" }));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Genres.Count(IsNull).ShouldBe(1);
        features.Genres.Count.ShouldBe(2);
    }

    [Fact]
    public void From_CaseEquivalentDirectorDuplicates_CollapseRegardlessOfOrder()
    {
        // arrange
        var first = CreateMovie(new MovieMetadata("Title", directors: new[] { "Director A", "director a", "DIRECTOR A" }));
        var second = CreateMovie(new MovieMetadata("Title", directors: new[] { "DIRECTOR A", "Director A", "director a" }));

        // act
        var firstFeatures = MovieFeaturesMapper.From(first);
        var secondFeatures = MovieFeaturesMapper.From(second);

        // assert
        firstFeatures.Directors.Count.ShouldBe(1);
        secondFeatures.Directors.Count.ShouldBe(1);
        firstFeatures.ShouldBe(secondFeatures);
    }

    [Fact]
    public void From_DirectorsWithBlankAndSpacedText_KeepsTextWithoutTrimmingOrCaseRewrite()
    {
        // arrange
        var movie = CreateMovie(new MovieMetadata("Title", directors: new[] { "", "  Director A  " }));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Directors.Count.ShouldBe(2);
        features.Directors.ShouldContain("");
        features.Directors.ShouldContain("  Director A  ");
        features.Directors.ShouldNotContain("Director A");
    }

    [Fact]
    public void From_FullPlotNullEmptyWhitespaceAndMixedCase_IsPreserved()
    {
        // arrange
        var nullPlot = CreateMovie(new MovieMetadata("Title", synopsis: null));
        var emptyPlot = CreateMovie(new MovieMetadata("Title", synopsis: ""));
        var whitespacePlot = CreateMovie(new MovieMetadata("Title", synopsis: "   "));
        var mixedCasePlot = CreateMovie(new MovieMetadata("Title", synopsis: "MiXeD Plot"));

        // act
        var nullFeatures = MovieFeaturesMapper.From(nullPlot);
        var emptyFeatures = MovieFeaturesMapper.From(emptyPlot);
        var whitespaceFeatures = MovieFeaturesMapper.From(whitespacePlot);
        var mixedCaseFeatures = MovieFeaturesMapper.From(mixedCasePlot);

        // assert
        nullFeatures.FullPlot.ShouldBeNull();
        emptyFeatures.FullPlot.ShouldBe("");
        whitespaceFeatures.FullPlot.ShouldBe("   ");
        mixedCaseFeatures.FullPlot.ShouldBe("MiXeD Plot");
    }

    [Fact]
    public void From_EnabledSignals_UnionsBaseCastAndFullCastCaseInsensitively()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(
            signals: new MovieSignalSnapshot(
                fullCastAvailability: SignalAvailability.Available,
                fullCast: ["Actor A", "ACTOR B", "Actor C"])));

        // act
        var features = MovieFeaturesMapper.From(movie, includeSignals: true);

        // assert
        features.Cast.SetEquals(["Actor A", "Actor B", "Actor C"]).ShouldBeTrue();
    }

    [Fact]
    public void From_DisabledSignals_KeepsBaseCastAndCollectionMetadataOnly()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(
            signals: new MovieSignalSnapshot(
                SignalAvailability.Available,
                [new MovieKeyword(5, "heist")],
                SignalAvailability.Available,
                ["Actor C"],
                SignalAvailability.Available)));

        // act
        var features = MovieFeaturesMapper.From(movie);

        // assert
        features.Cast.SetEquals(["Actor A", "Actor B"]).ShouldBeTrue();
        features.Keywords.ShouldBeEmpty();
        features.CollectionId.ShouldBe(2344);
    }

    [Fact]
    public void From_EnabledAvailableKeywords_MapsKeywordIds()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(
            signals: new MovieSignalSnapshot(
                SignalAvailability.Available,
                [new MovieKeyword(5, "heist"), new MovieKeyword(9, "sequel")])));

        // act
        var features = MovieFeaturesMapper.From(movie, includeSignals: true);

        // assert
        features.Keywords.ShouldBe([5, 9], ignoreOrder: true);
    }

    [Fact]
    public void From_EnabledKnownEmptySignals_YieldsNoKeywordTermAndNoCollectionTerm()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(
            signals: new MovieSignalSnapshot(
                SignalAvailability.KnownEmpty,
                fullCastAvailability: SignalAvailability.KnownEmpty,
                collectionAvailability: SignalAvailability.KnownEmpty)));

        // act
        var features = MovieFeaturesMapper.From(movie, includeSignals: true);

        // assert
        features.Cast.SetEquals(["Actor A", "Actor B"]).ShouldBeTrue();
        features.Keywords.ShouldBeEmpty();
        features.CollectionId.ShouldBe(2344);
    }

    [Fact]
    public void From_EnabledUnavailableSignals_YieldsNoKeywordOrCastTermsAndKeepsCollectionIdentity()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(signals: new MovieSignalSnapshot()));

        // act
        var features = MovieFeaturesMapper.From(movie, includeSignals: true);

        // assert
        features.Cast.SetEquals(["Actor A", "Actor B"]).ShouldBeTrue();
        features.Keywords.ShouldBeEmpty();
        features.CollectionId.ShouldBe(2344);
    }

    [Fact]
    public void From_EnabledSignalsWithoutSnapshot_UsesCollectionIdentityAndBaseCast()
    {
        // arrange
        var movie = CreateMovie(SignalMetadata(signals: null));

        // act
        var features = MovieFeaturesMapper.From(movie, includeSignals: true);

        // assert
        features.Cast.SetEquals(["Actor A", "Actor B"]).ShouldBeTrue();
        features.Keywords.ShouldBeEmpty();
        features.CollectionId.ShouldBe(2344);
    }

    private static MovieMetadata SignalMetadata(MovieSignalSnapshot? signals) =>
        new(
            "Title",
            actors: ["Actor A", "Actor B"],
            collectionId: 2344,
            collectionName: "The Matrix Collection",
            signals: signals);

    private static string NullElement()
    {
        // ReSharper disable once NullableWarningSuppressionIsUsed // the null member is the subject of this test.
        return null!;
    }

    private static bool IsNull(object? value) => value is null;

    private static Movie CreateMovie(MovieMetadata? metadata) =>
        Movie.Rehydrate(
            new MovieId(1),
            "Title",
            new LibraryPath("C:/library/title.mkv"),
            new MediaFormat("mkv"),
            false,
            metadata,
            EnrichmentStatus.Enriched,
            Now,
            1,
            null,
            Now);
}
