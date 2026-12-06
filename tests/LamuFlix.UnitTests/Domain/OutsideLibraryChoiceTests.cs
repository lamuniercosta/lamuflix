using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class OutsideLibraryChoiceTests
{
    [Fact]
    public void Choices_CarryWireNamesAndStoredValues()
    {
        // assert
        OutsideLibraryChoice.Liked.WireValue.ShouldBe("liked");
        OutsideLibraryChoice.Watched.WireValue.ShouldBe("watched");
        OutsideLibraryChoice.NotInterested.WireValue.ShouldBe("notInterested");
        OutsideLibraryChoice.Liked.StoredValue.ShouldBe("liked");
        OutsideLibraryChoice.Watched.StoredValue.ShouldBe("watched");
        OutsideLibraryChoice.NotInterested.StoredValue.ShouldBe("not-interested");
    }

    [Theory]
    [InlineData("liked")]
    [InlineData("watched")]
    [InlineData("notInterested")]
    public void TryFromWireValue_KnownWireValue_ReturnsMatchingChoice(string wireValue)
    {
        // act
        var found = OutsideLibraryChoice.TryFromWireValue(wireValue, out var choice);

        // assert
        found.ShouldBeTrue();
        choice.ShouldNotBeNull();
        choice.WireValue.ShouldBe(wireValue);
    }

    [Theory]
    [InlineData("Liked")]
    [InlineData("NOTINTERESTED")]
    [InlineData("unliked")]
    [InlineData("")]
    public void TryFromWireValue_UnknownWireValue_ReturnsFalse(string wireValue)
    {
        // act
        var found = OutsideLibraryChoice.TryFromWireValue(wireValue, out var choice);

        // assert
        found.ShouldBeFalse();
        choice.ShouldBeNull();
    }

    [Fact]
    public void TryFromWireValue_NullWireValue_ReturnsFalse()
    {
        // act
        var found = OutsideLibraryChoice.TryFromWireValue(null, out var choice);

        // assert
        found.ShouldBeFalse();
        choice.ShouldBeNull();
    }
}
