using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Infrastructure.Recommendations;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class GetOutsideLibraryRecommendationsQueryValidatorTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public async Task Validate_PositiveBatch_IsValid(int batch)
    {
        // act
        var result = await new GetOutsideLibraryRecommendationsQueryValidator().ValidateAsync(
            new GetOutsideLibraryRecommendationsQuery(batch),
            CancellationToken.None);

        // assert
        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task Validate_NonpositiveBatch_IsInvalid(int batch)
    {
        // act
        var result = await new GetOutsideLibraryRecommendationsQueryValidator().ValidateAsync(
            new GetOutsideLibraryRecommendationsQuery(batch),
            CancellationToken.None);

        // assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(failure =>
            failure.PropertyName == nameof(GetOutsideLibraryRecommendationsQuery.Batch));
    }
}
