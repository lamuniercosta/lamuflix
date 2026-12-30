using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;

namespace LamuFlix.UnitTests.Features.Enrichment;

public sealed class EnrichmentRetryPolicyTests
{
    private const int MaxAttempts = 3;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Decide_RetryableCategoryBelowLimit_ReturnsRetry(int attempt)
    {
        // arrange
        var category = EnrichmentFailureCategory.ProviderUnavailable;

        // act
        var decision = EnrichmentRetryPolicy.Decide(category, attempt, MaxAttempts);

        // assert
        decision.ShouldNotBeNull();
        decision.Action.ShouldBe(EnrichmentFailureAction.Retry);
        decision.NextAttempt.ShouldBe(attempt + 1);
    }

    public static TheoryData<EnrichmentFailureCategory> DelayedCategories() =>
        new() { EnrichmentFailureCategory.RateLimited, EnrichmentFailureCategory.QuotaExhausted };

    [Theory]
    [MemberData(nameof(DelayedCategories))]
    public void Decide_DelayedCategory_ReturnsRetryDelayed(EnrichmentFailureCategory category)
    {
        // act
        var decision = EnrichmentRetryPolicy.Decide(category, attempt: 1, MaxAttempts);

        // assert
        decision.ShouldNotBeNull();
        decision.Action.ShouldBe(EnrichmentFailureAction.RetryDelayed);
        decision.NextAttempt.ShouldBe(2);
    }

    [Fact]
    public void Decide_NonRetryableCategory_ReturnsNull()
    {
        // arrange
        var category = EnrichmentFailureCategory.InvalidResponse;

        // act
        var decision = EnrichmentRetryPolicy.Decide(category, attempt: 1, MaxAttempts);

        // assert
        decision.ShouldBeNull();
    }

    [Fact]
    public void Decide_RetryableCategoryAtMaxAttempts_ReturnsNull()
    {
        // arrange
        var category = EnrichmentFailureCategory.ProviderUnavailable;

        // act
        var decision = EnrichmentRetryPolicy.Decide(category, MaxAttempts, MaxAttempts);

        // assert
        decision.ShouldBeNull();
    }
}