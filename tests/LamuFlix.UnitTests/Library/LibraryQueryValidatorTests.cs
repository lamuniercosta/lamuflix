using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Library;
using LamuFlix.Core.Library;
using LamuFlix.Infrastructure.Library;

namespace LamuFlix.UnitTests.Library;

public sealed class LibraryQueryValidatorTests
{
    private readonly BrowseMoviesQueryValidator browseValidator = new();

    [Fact]
    public void BrowseValidator_MissingSortAndDirection_FailsBothNestedProperties()
    {
        // arrange

        // act
        var result = browseValidator.Validate(new BrowseMoviesQuery(new MovieQuery { Page = new Page(1, 20) }));

        // assert
        result.Errors.Select(error => error.PropertyName).ShouldBe(["Query.Sort", "Query.Direction"]);
    }

    [Fact]
    public void BrowseValidator_InvertedYearRange_FailsTheNestedYearProperty()
    {
        // arrange
        var query = Accepted() with { Year = new YearRange(2000, 1999) };

        // act
        var result = browseValidator.Validate(new BrowseMoviesQuery(query));

        // assert
        result.Errors.ShouldContain(error => error.PropertyName == "Query.Year");
    }

    private static MovieQuery Accepted() => new()
    {
        Sort = MovieSort.Title,
        Direction = SortDirection.Ascending,
        Page = new Page(1, 20),
    };
}
