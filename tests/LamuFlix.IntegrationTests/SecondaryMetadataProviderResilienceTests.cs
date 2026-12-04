using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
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
public sealed class SecondaryMetadataProviderResilienceTests(SecondaryMetadataProviderProbe probe)
    : IClassFixture<SecondaryMetadataProviderProbe>, IAsyncLifetime
{
    private static readonly string OmdbFoundBody = LoopbackWireMock.Body("omdb", "solaris-found-runtime");

    public ValueTask InitializeAsync()
    {
        probe.Reset();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task FindAsync_TransientServerErrorThenSuccess_FollowsTheTmdbWireSequence()
    {
        // arrange
        probe.Server
            .Given(Request.Create().WithPath("/3/search/movie").UsingGet())
            .InScenario("transient")
            .WillSetStateTo("recovered")
            .RespondWith(Response.Create().WithStatusCode(503));
        probe.Server
            .Given(Request.Create().WithPath("/3/search/movie").UsingGet())
            .InScenario("transient")
            .WhenStateIs("recovered")
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(SecondaryMetadataProviderProbe.Fixture("Search", "found.json")));
        probe.StubDetails(603, SecondaryMetadataProviderProbe.Fixture("Details", "found.json"));
        var services = probe.BuildServices();

        // act
        _ = await FindAsync(services, TestContext.Current.CancellationToken);

        // assert
        probe.RequestPaths.ShouldBe(
            ["/3/search/movie", "/3/search/movie", "/3/movie/603", "/3/movie/603/keywords", "/3/movie/603/credits", "/3/movie/603/recommendations", "/3/movie/603/videos", "/3/movie/603/videos"]);
    }

    [Fact]
    public async Task FindAsync_WhenTheSecondaryBreakerOpens_LeavesOmdbCallableAndItsBreakerUntouched()
    {
        // arrange
        probe.StubSearch(string.Empty, statusCode: 500);
        probe.StubPath("/", statusCode: 200, body: OmdbFoundBody);
        var services = probe.BuildServices(new Dictionary<string, string?>
        {
            [SecondaryMetadataProviderProbe.Resilience(nameof(MetadataProviderResilienceOptions.MinimumThroughput))] = "2",
        });

        // act
        _ = await FindAsync(services, TestContext.Current.CancellationToken);
        _ = await FindAsync(services, TestContext.Current.CancellationToken);
        var requestsBeforeOmdb = probe.RequestCount;
        var omdb = await services
            .GetRequiredService<IMetadataProvider>()
            .FindAsync(new MetadataLookup("Solaris", null), TestContext.Current.CancellationToken);
        var omdbHealth = await CheckAsync(services, SecondaryMetadataProviderProbe.PrimaryCheckName);

        // assert
        probe.RequestCount.ShouldBe(requestsBeforeOmdb + 1);
        Metadata(omdb).Title.ShouldBe("Solaris");
        omdbHealth.Status.ShouldBe(HealthStatus.Healthy);
    }

    [Fact]
    public async Task FindAsync_CancelledDuringTheRequest_ThrowsOperationCanceled()
    {
        // arrange
        using var slow = LoopbackWireMock.Start();
        slow.Given(Request.Create().WithPath("/3/search/movie").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(SecondaryMetadataProviderProbe.Fixture("Search", "found.json"))
                .WithDelay(TimeSpan.FromSeconds(2)));
        var services = probe.BuildServices(new Dictionary<string, string?>
        {
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = string.Concat(slow.Urls[0], "/3"),
        });
        var provider = services.GetRequiredService<TmdbMetadataProvider>();

        // act
        var act = async () =>
        {
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            await provider.FindAsync(new MetadataLookup("The Matrix", null), cancellation.Token);
        };

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
    }

    private static async Task<MetadataLookupResult> FindAsync(IServiceProvider services, CancellationToken ct) =>
        await services
            .GetRequiredService<TmdbMetadataProvider>()
            .FindAsync(new MetadataLookup("The Matrix", null), ct);

    private static async Task<HealthReportEntry> CheckAsync(IServiceProvider services, string name) =>
        (await services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == name, TestContext.Current.CancellationToken))
        .Entries[name];

    private static MovieMetadata Metadata(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Found>().Metadata;
}
