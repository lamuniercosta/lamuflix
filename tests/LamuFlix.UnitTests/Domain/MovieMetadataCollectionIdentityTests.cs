using System;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class MovieMetadataCollectionIdentityTests
{
    [Fact]
    public void Constructor_CollectionIdWithoutName_ThrowsArgumentException()
    {
        // act
        var thrown = Should.Throw<ArgumentException>(
            () => new MovieMetadata("The Matrix", collectionId: 2344));

        // assert
        thrown.Message.ShouldContain("required together");
    }

    [Fact]
    public void Constructor_CollectionNameWithoutId_ThrowsArgumentException()
    {
        // act
        var thrown = Should.Throw<ArgumentException>(
            () => new MovieMetadata("The Matrix", collectionName: "The Matrix Collection"));

        // assert
        thrown.Message.ShouldContain("required together");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Constructor_NonPositiveCollectionId_ThrowsArgumentOutOfRangeException(int collectionId)
    {
        // act
        var thrown = Should.Throw<ArgumentOutOfRangeException>(
            () => new MovieMetadata("The Matrix", collectionId: collectionId, collectionName: "The Matrix Collection"));

        // assert
        thrown.ParamName.ShouldBe("collectionId");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Constructor_BlankCollectionName_ThrowsArgumentException(string collectionName)
    {
        // act
        var thrown = Should.Throw<ArgumentException>(
            () => new MovieMetadata("The Matrix", collectionId: 2344, collectionName: collectionName));

        // assert
        thrown.ParamName.ShouldBe("collectionName");
    }
}
