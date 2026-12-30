using System;
using System.Collections.Generic;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class MovieMetadataCollectionsTests
{
    [Fact]
    public void Constructor_WithGenresAndWriters_KeepsValuesInSuppliedOrder()
    {
        // act
        var metadata = new MovieMetadata(
            "Arrival",
            genres: new[] { "Drama", "Sci-Fi" },
            writers: new[] { "Writer A", "Writer B" });

        // assert
        metadata.Genres.ShouldBe(new[] { "Drama", "Sci-Fi" });
        metadata.Writers.ShouldBe(new[] { "Writer A", "Writer B" });
    }

    [Fact]
    public void Constructor_Genres_CopiesInputSoLaterSourceMutationDoesNotLeak()
    {
        // arrange
        var genres = new List<string> { "Drama" };

        // act
        var metadata = new MovieMetadata("Arrival", genres: genres);
        genres.Add("Comedy");

        // assert
        metadata.Genres.ShouldBe(new[] { "Drama" });
    }

    [Fact]
    public void Constructor_Writers_CopiesInputSoLaterSourceMutationDoesNotLeak()
    {
        // arrange
        var writers = new List<string> { "Writer A" };

        // act
        var metadata = new MovieMetadata("Arrival", writers: writers);
        writers.Add("Writer B");

        // assert
        metadata.Writers.ShouldBe(new[] { "Writer A" });
    }

    [Fact]
    public void Genres_CannotBeMutatedThroughIListCast()
    {
        // arrange
        var metadata = new MovieMetadata("Arrival", genres: new[] { "Drama" });

        // act
        var exposed = (IList<string>)metadata.Genres;

        // assert
        Should.Throw<NotSupportedException>(() => exposed.Add("Comedy"));
        metadata.Genres.ShouldBe(new[] { "Drama" });
    }

    [Fact]
    public void Writers_CannotBeMutatedThroughIListCast()
    {
        // arrange
        var metadata = new MovieMetadata("Arrival", writers: new[] { "Writer A" });

        // act
        var exposed = (IList<string>)metadata.Writers;

        // assert
        Should.Throw<NotSupportedException>(() => exposed.Add("Writer B"));
        metadata.Writers.ShouldBe(new[] { "Writer A" });
    }

    [Fact]
    public void Genres_AreNotExposedAsMutableArray()
    {
        // arrange
        var metadata = new MovieMetadata("Arrival", genres: new[] { "Drama" });

        // act & assert
        metadata.Genres.ShouldNotBeOfType<string[]>();
        metadata.Writers.ShouldNotBeOfType<string[]>();
    }
}
