using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Infrastructure.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryValidatorTests
{
    [Fact]
    public async Task Validate_Defaults_AreValid()
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery());

        // assert
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 20)]
    [InlineData(2, 100)]
    [InlineData(int.MaxValue, 100)]
    public async Task Validate_PageAndPageSizeWithinDomain_AreValid(int page, int pageSize)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(page, pageSize));

        // assert
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task Validate_NonpositivePage_IsInvalid(int page)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(page));

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName == nameof(GetOutsideLibraryRecommendationsQuery.Page));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    [InlineData(int.MaxValue)]
    public async Task Validate_PageSizeOutsideDomain_IsInvalid(int pageSize)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(1, pageSize));

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName == nameof(GetOutsideLibraryRecommendationsQuery.PageSize));
    }

    [Fact]
    public async Task Validate_NullSort_IsInvalid()
    {
        // arrange
        var query = new GetOutsideLibraryRecommendationsQuery
        {
            // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
            Sort = null!,
        };

        // act
        var result = await Validate(query);

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName == nameof(GetOutsideLibraryRecommendationsQuery.Sort));
    }

    [Theory]
    [InlineData("movie:1")]
    [InlineData("movie:42")]
    [InlineData("tmdb:1")]
    [InlineData("tmdb:999999")]
    [InlineData("movie:2147483647")]
    public async Task Validate_CanonicalSeed_IsValid(string seed)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(seeds: [seed]));

        // assert
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("movie:")]
    [InlineData("tmdb:")]
    [InlineData("movie:0")]
    [InlineData("movie:01")]
    [InlineData("movie:-1")]
    [InlineData("movie:+1")]
    [InlineData("movie: 1")]
    [InlineData("movie:1 ")]
    [InlineData("Movie:1")]
    [InlineData("MOVIE:1")]
    [InlineData("tmdb:abc")]
    [InlineData("foo:1")]
    [InlineData("movie1")]
    [InlineData(":1")]
    [InlineData("movie:999999999999999999999")]
    [InlineData("movie:2147483648")]
    public async Task Validate_NoncanonicalSeed_IsInvalid(string seed)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(seeds: [seed]));

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName.StartsWith(nameof(GetOutsideLibraryRecommendationsQuery.Seeds), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1990)]
    [InlineData(2020)]
    [InlineData(9990)]
    public async Task Validate_CanonicalDecade_IsValid(int decade)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(decades: [decade]));

        // assert
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1990)]
    [InlineData(5)]
    [InlineData(999)]
    [InlineData(2025)]
    [InlineData(1995)]
    [InlineData(10000)]
    [InlineData(1001)]
    public async Task Validate_NoncanonicalDecade_IsInvalid(int decade)
    {
        // act
        var result = await Validate(new GetOutsideLibraryRecommendationsQuery(decades: [decade]));

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName.StartsWith(nameof(GetOutsideLibraryRecommendationsQuery.Decades), StringComparison.Ordinal));
    }

    private static Task<FluentValidation.Results.ValidationResult> Validate(
        GetOutsideLibraryRecommendationsQuery query) =>
        new GetOutsideLibraryRecommendationsQueryValidator().ValidateAsync(query, CancellationToken.None);
}
