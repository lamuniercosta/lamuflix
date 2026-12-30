using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SecondaryMetadataProviderCollection.Name)]
public sealed class SecondaryMetadataProviderCompositionTests(SecondaryMetadataProviderProbe probe)
    : IClassFixture<SecondaryMetadataProviderProbe>, IAsyncLifetime
{
    private const string UnauthorizedAdvice = "TMDb API key";

    public ValueTask InitializeAsync()
    {
        probe.Reset();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TmdbCallPacer_ResolvedThroughComposition_IsSharedBetweenScopes()
    {
        // arrange
        probe.StubFoundLookup();
        var services = probe.BuildServices();
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<TmdbMetadataProvider>();
        var second = secondScope.ServiceProvider.GetRequiredService<TmdbMetadataProvider>();
        var lookup = new MetadataLookup("The Matrix", null);
        var ct = TestContext.Current.CancellationToken;

        // act
        var watch = Stopwatch.StartNew();
        var results = await Task.WhenAll(
            first.FindAsync(lookup, ct),
            first.FindAsync(lookup, ct),
            second.FindAsync(lookup, ct),
            second.FindAsync(lookup, ct));
        watch.Stop();

        // assert
        second.ShouldNotBeSameAs(first);
        secondScope.ServiceProvider.GetRequiredService<TmdbCallPacer>()
            .ShouldBeSameAs(firstScope.ServiceProvider.GetRequiredService<TmdbCallPacer>());
        results.All(result => result is MetadataLookupResult.Found).ShouldBeTrue();
        watch.Elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(120));
    }

    [Fact]
    public async Task TmdbThrottling_WhenTheServerAnswers429Once_LookupReturnsFullDataAndTheSharedPacerSlowsDown()
    {
        // arrange
        probe.Server.Given(Request.Create().WithPath("/3/search/movie").UsingGet())
            .InScenario("tmdb-throttling-once")
            .WillSetStateTo("retry")
            .RespondWith(Response.Create().WithStatusCode(429).WithHeader("Retry-After", "1"));
        probe.Server.Given(Request.Create().WithPath("/3/search/movie").UsingGet())
            .InScenario("tmdb-throttling-once")
            .WhenStateIs("retry")
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(SecondaryMetadataProviderProbe.Fixture("Search", "found.json")));
        probe.StubDetails(603, SecondaryMetadataProviderProbe.Fixture("Details", "found.json"));
        var services = probe.BuildServices();
        var pacer = services.GetRequiredService<TmdbCallPacer>();

        // act
        var result = await services
            .GetRequiredService<TmdbMetadataProvider>()
            .FindAsync(new MetadataLookup("The Matrix", null), TestContext.Current.CancellationToken);

        // assert
        result.ShouldBeOfType<MetadataLookupResult.Found>().Metadata.Title.ShouldBe("The Matrix");
        pacer.CurrentInterval.ShouldBe(TimeSpan.FromMilliseconds(100));
        probe.RequestPaths.Count(path => path == "/3/search/movie").ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task SecondaryHealth_AfterUnauthorized_IsUnhealthyAndLeavesThePrimaryCheckHealthy()
    {
        // arrange
        probe.StubSearch(string.Empty, statusCode: 401);
        var services = probe.BuildServices();
        await FindAsync(services);

        // act
        var secondary = await CheckAsync(services, SecondaryMetadataProviderProbe.CheckName);
        var primary = await CheckAsync(services, SecondaryMetadataProviderProbe.PrimaryCheckName);

        // assert
        secondary.Status.ShouldBe(HealthStatus.Unhealthy);
        secondary.Description.ShouldNotBeNull().ShouldContain(UnauthorizedAdvice);
        primary.Status.ShouldBe(HealthStatus.Healthy);
    }

    private static Task FindAsync(IServiceProvider services) =>
        services
            .GetRequiredService<TmdbMetadataProvider>()
            .FindAsync(new MetadataLookup("The Matrix", null), TestContext.Current.CancellationToken);

    private static async Task<HealthReportEntry> CheckAsync(IServiceProvider services, string name) =>
        (await services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == name, TestContext.Current.CancellationToken))
        .Entries[name];
}
