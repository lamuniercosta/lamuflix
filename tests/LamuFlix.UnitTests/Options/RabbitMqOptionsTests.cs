using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class RabbitMqOptionsTests
{
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(1, 4, 4)]
    [InlineData(8, 4, 8)]
    [InlineData(8, 1, 8)]
    [InlineData(100, 1, 100)]
    [InlineData(2, 6, 6)]
    [InlineData(1, 32, 32)]
    public void EffectivePrefetch_IsTheLargerOfPrefetchAndEnrichmentConcurrency(
        ushort prefetch,
        int concurrency,
        ushort expected)
    {
        // arrange
        var options = new RabbitMqOptions { HostName = "localhost", Prefetch = prefetch, EnrichmentConcurrency = concurrency };

        // act
        var effective = options.EffectivePrefetch;

        // assert
        effective.ShouldBe(expected);
    }

    [Fact]
    public void ToString_Password_IsRedacted()
    {
        // arrange
        var options = new RabbitMqOptions
        {
            HostName = "localhost",
            UserName = "lamuflix",
            Password = "super-secret-value",
        };

        // act
        var printed = options.ToString();

        // assert
        printed.ShouldNotContain("super-secret-value");
        printed.ShouldContain("Password = ***");
    }

    [Fact]
    public void ToString_NonSecretMembers_AreStillPrinted()
    {
        // arrange
        var options = new RabbitMqOptions { HostName = "broker.internal", UserName = "lamuflix" };

        // act
        var printed = options.ToString();

        // assert
        printed.ShouldContain("broker.internal");
        printed.ShouldContain("lamuflix");
    }
}
