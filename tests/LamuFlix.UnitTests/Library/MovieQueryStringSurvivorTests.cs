using System;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;

namespace LamuFlix.UnitTests.Library;

public sealed class MovieQueryStringSurvivorTests
{
    private const string Required = "sort=Title&direction=Ascending&page=1&pageSize=20";

    [Fact]
    public void Format_NullQuery_ThrowsArgumentNullException()
    {
        // arrange
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var thrown = Should.Throw<ArgumentNullException>(() => MovieQueryString.Format(null!));

        // assert
        thrown.ParamName.ShouldBe("query");
    }

    [Fact]
    public void Format_MissingSort_ThrowsNamingTheSortKey()
    {
        // arrange
        var query = new MovieQuery { Direction = SortDirection.Ascending, Page = new Page(1, 20) };

        // act
        var thrown = Should.Throw<ArgumentException>(() => MovieQueryString.Format(query));

        // assert
        thrown.Message.ShouldStartWith("'sort' is required to format a query.");
    }

    [Fact]
    public void TryParse_StatusInDifferentCase_ReturnsFalse()
    {
        // arrange
        var raw = $"statuses=failed&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_DirectionInDifferentCase_ReturnsFalse()
    {
        // arrange
        var raw = "sort=Title&direction=descending&page=1&pageSize=20";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_NullString_ReturnsFalse()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParse(null, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_EmptyString_ReturnsFalse()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParse(string.Empty, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_DuplicateText_ReturnsFalse()
    {
        // arrange
        var raw = $"text=first&text=second&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_ValidStatus_AddsStatus()
    {
        // arrange
        var raw = $"statuses=Failed&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.Statuses.ShouldBe([EnrichmentStatus.Failed]);
    }

    [Fact]
    public void TryParse_RepeatedStatuses_KeepsEachInOrder()
    {
        // arrange
        var raw = $"statuses=Pending&statuses=NotFound&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.Statuses.ShouldBe([EnrichmentStatus.Pending, EnrichmentStatus.NotFound]);
    }

    [Fact]
    public void TryParse_UnknownStatusName_ReturnsFalse()
    {
        // arrange
        var raw = $"statuses=Bogus&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_EmptyStatus_ReturnsFalse()
    {
        // arrange
        var raw = $"statuses=&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_ValidDirection_SetsDirection()
    {
        // arrange
        var raw = "sort=Year&direction=Descending&page=1&pageSize=20";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.Direction.ShouldBe(SortDirection.Descending);
    }

    [Fact]
    public void TryParse_DuplicateValidDirection_ReturnsFalse()
    {
        // arrange
        var raw = "sort=Title&direction=Ascending&direction=Descending&page=1&pageSize=20";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_InvalidDirectionName_ReturnsFalse()
    {
        // arrange
        var raw = "sort=Title&direction=Sideways&page=1&pageSize=20";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_DuplicatePage_ReturnsFalse()
    {
        // arrange
        var raw = "sort=Title&direction=Ascending&page=1&page=2&pageSize=20";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_EmptyPageSize_ReturnsFalse()
    {
        // arrange
        var raw = "sort=Title&direction=Ascending&page=1&pageSize=";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_DuplicateYearMin_ReturnsFalse()
    {
        // arrange
        var raw = $"yearMin=1990&yearMin=2000&yearMax=2010&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_NonIntegerRuntimeMin_ReturnsFalse()
    {
        // arrange
        var raw = $"runtimeMin=abc&runtimeMax=120&runtimeIncludeUnknown=true&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_EmptyRuntimeBounds_ParsesAsOpenRange()
    {
        // arrange
        var raw = $"runtimeMin=&runtimeMax=&runtimeIncludeUnknown=false&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.Runtime.ShouldBe(new RuntimeRange(null, null, false));
    }

    [Fact]
    public void TryParse_DuplicateInWatchlist_ReturnsFalse()
    {
        // arrange
        var raw = $"inWatchlist=true&inWatchlist=false&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_ValidInWatchlist_SetsFlag()
    {
        // arrange
        var raw = $"inWatchlist=false&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.InWatchlist.ShouldBe(false);
    }

    [Fact]
    public void TryParse_SegmentWithoutEquals_ReturnsFalse()
    {
        // arrange
        var raw = $"{Required}&bogus";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_SegmentStartingWithEquals_ReturnsFalse()
    {
        // arrange
        var raw = $"=Title&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParseRatingBound_LeadingDotFraction_ReturnsFalse()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParseRatingBound(".5", out var bound);

        // assert
        parsed.ShouldBeFalse();
        bound.ShouldBeNull();
    }

    [Fact]
    public void TryParseRatingBound_TrailingDot_ReturnsFalse()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParseRatingBound("7.", out var bound);

        // assert
        parsed.ShouldBeFalse();
        bound.ShouldBeNull();
    }

    [Fact]
    public void TryParseRatingBound_LeadingSign_ReturnsFalse()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParseRatingBound("+7", out var bound);

        // assert
        parsed.ShouldBeFalse();
        bound.ShouldBeNull();
    }

    [Fact]
    public void TryParse_ValidFolderCollection_SetsFolderCollection()
    {
        // arrange
        var raw = $"folderCollection=Dune%20Collection&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.FolderCollection.ShouldBe("Dune Collection");
    }

    [Fact]
    public void TryParse_AbsentFolderCollection_LeavesFolderCollectionNull()
    {
        // arrange
        // act
        var parsed = MovieQueryString.TryParse(Required, out var query);

        // assert
        parsed.ShouldBeTrue();
        query.ShouldNotBeNull();
        query.FolderCollection.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("%20%20")]
    [InlineData("Bond/Collection")]
    [InlineData("Bond%5CCollection")]
    public void TryParse_InvalidFolderCollection_ReturnsFalse(string raw)
    {
        // arrange
        var queryString = $"folderCollection={raw}&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(queryString, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void TryParse_RepeatedFolderCollection_ReturnsFalse()
    {
        // arrange
        var raw = $"folderCollection=One&folderCollection=Two&{Required}";

        // act
        var parsed = MovieQueryString.TryParse(raw, out var query);

        // assert
        parsed.ShouldBeFalse();
        query.ShouldBeNull();
    }

    [Fact]
    public void Format_FolderCollection_EmitsFolderCollectionKey()
    {
        // arrange
        var query = new MovieQuery { Sort = MovieSort.Title, Direction = SortDirection.Ascending, Page = new Page(1, 20), FolderCollection = "Dune Collection" };

        // act
        var formatted = MovieQueryString.Format(query);

        // assert
        formatted.Split('&').ShouldContain("folderCollection=Dune%20Collection");
    }

    [Fact]
    public void Format_AbsentFolderCollection_OmitsFolderCollectionKey()
    {
        // arrange
        var query = new MovieQuery { Sort = MovieSort.Title, Direction = SortDirection.Ascending, Page = new Page(1, 20) };

        // act
        var formatted = MovieQueryString.Format(query);

        // assert
        formatted.ShouldNotContain("folderCollection");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Bond/Collection")]
    public void Format_InvalidFolderCollection_Throws(string folderCollection)
    {
        // arrange
        var query = new MovieQuery { Sort = MovieSort.Title, Direction = SortDirection.Ascending, Page = new Page(1, 20), FolderCollection = folderCollection };

        // act
        var thrown = Should.Throw<ArgumentException>(() => MovieQueryString.Format(query));

        // assert
        thrown.Message.ShouldStartWith("'folderCollection' must be a non-empty folder name to format a query.");
    }
}
