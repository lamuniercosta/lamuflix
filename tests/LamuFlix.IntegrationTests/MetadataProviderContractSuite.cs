using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public abstract class MetadataProviderContractSuite : ProviderContractHarness, IDisposable
{
    public void Dispose() => StopServer();
    private static readonly DateTimeOffset FixedNow = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
    private static readonly TimeSpan RetryAfterDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(100);

    protected abstract string ExpectedTitle { get; }

    protected abstract string ExpectedImdbId { get; }

    protected abstract int ExpectedYear { get; }

    protected abstract string FakeApiKey { get; }

    protected abstract string ExpectedKeyAdvice { get; }

    protected abstract string ProviderTagValue { get; }

    protected abstract string HealthCheckName { get; }

    protected abstract ServiceProvider BuildProviderHost(
        Uri baseUrl,
        IDictionary<string, string?>? overrides = null);

    protected abstract IMetadataProvider ResolveProvider(ServiceProvider host);

    protected abstract void StubFoundByTitleAndYear();

    protected abstract void StubFoundByImdbId();

    protected abstract void StubNotFound();

    protected abstract void StubStatus(
        int statusCode,
        TimeSpan? retryAfter = null,
        TimeSpan? delay = null);

    protected abstract void StubUnauthorized();

    protected abstract void StubTransientThenSuccess();

    protected abstract void StubRetryAfterThenSuccess();

    [Fact]
    public async Task FindByImdbId_ReturnsFound()
    {
        // arrange
        StubFoundByImdbId();
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByImdbId, TestContext.Current.CancellationToken);

        // assert
        Metadata(result).Title.ShouldBe(ExpectedTitle);
    }

    [Fact]
    public async Task FindByTitleAndYear_ReturnsFound()
    {
        // arrange
        StubFoundByTitleAndYear();
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitleAndYear, TestContext.Current.CancellationToken);

        // assert
        Metadata(result).Title.ShouldBe(ExpectedTitle);
    }

    [Fact]
    public async Task FindByTitle_WhenNothingMatches_ReturnsNotFound()
    {
        // arrange
        StubNotFound();
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        result.ShouldBeOfType<MetadataLookupResult.NotFound>();
    }

    [Fact]
    public async Task OrdinaryUnauthorized_FailsAsKeyProblemWithOneRequestAndUnauthorizedRecording()
    {
        // arrange
        StubUnauthorized();
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.InvalidResponse);
        Server.LogEntries.Count.ShouldBe(1);
        var health = await CheckHealthAsync(host);
        health.Status.ShouldBe(HealthStatus.Unhealthy);
        health.Description.ShouldNotBeNull().ShouldContain(ExpectedKeyAdvice);
    }

    [Fact]
    public async Task RetryAfterInsideTheShippedBudget_WaitsAndRecovers()
    {
        // arrange
        StubRetryAfterThenSuccess();
        await using var host = BuildProviderHost(ServerBaseUrl);
        var clock = Stopwatch.StartNew();

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        clock.Stop();
        Metadata(result).Title.ShouldBe(ExpectedTitle);
        clock.Elapsed.ShouldBeGreaterThanOrEqualTo(RetryAfterDelay - Tolerance);
    }

    [Fact]
    public async Task RetryAfterPastTheShippedBudget_FailsWithoutASecondRequest()
    {
        // arrange
        StubStatus(429, retryAfter: TimeSpan.FromSeconds(30));
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        Server.LogEntries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task CancelledDuringTheBackoffWait_ThrowsOperationCanceled()
    {
        // arrange
        StubStatus(500, retryAfter: RetryAfterDelay);

        // act
        var act = async () =>
        {
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            await using var host = BuildProviderHost(ServerBaseUrl);
            await ResolveProvider(host).FindAsync(ByTitle, cancellation.Token);
        };

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
    }

    private MetadataLookup ByTitle => new(ExpectedTitle, null);

    private MetadataLookup ByTitleAndYear => new(ExpectedTitle, new ReleaseYear(ExpectedYear, FixedNow));

    private MetadataLookup ByImdbId => new(ExpectedTitle, null, new ImdbId(ExpectedImdbId));

    private static MovieMetadata Metadata(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Found>().Metadata;

    private static EnrichmentFailureCategory Category(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Failed>().Category;

    private async Task<HealthReportEntry> CheckHealthAsync(IServiceProvider host) =>
        (await host.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(check => check.Name == HealthCheckName, TestContext.Current.CancellationToken))
        .Entries[HealthCheckName];
}
