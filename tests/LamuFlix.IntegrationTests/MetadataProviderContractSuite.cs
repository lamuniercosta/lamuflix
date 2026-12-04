using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public abstract class MetadataProviderContractSuite : ProviderContractHarness, IDisposable
{
    public void Dispose() => StopServer();
    private const string ApplicationMeterName = "LamuFlix";
    private const string DurationInstrumentName = "lamuflix.enrichment.duration";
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
    public async Task AlwaysRateLimited_FailsAsRateLimitedAfterRetries()
    {
        // arrange
        StubStatus(429);
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.RateLimited);
        Server.LogEntries.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task AlwaysServerError_FailsAsProviderUnavailableAfterRetries()
    {
        // arrange
        StubStatus(500);
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        Server.LogEntries.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task ResponseSlowerThanTheShippedAttemptTimeout_FailsAsProviderUnavailable()
    {
        // arrange
        StubStatus(200, delay: TimeSpan.FromSeconds(2));
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
    }

    [Fact]
    public async Task UnreachableServer_FailsAsProviderUnavailable()
    {
        // arrange
        await using var host = BuildProviderHost(UnreachableBaseUrl());

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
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
    public async Task BreakerOpening_StopsFurtherRequests()
    {
        // arrange
        StubStatus(500);
        await using var host = BuildProviderHost(ServerBaseUrl, BreakerOverrides());

        // act
        var opening = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);
        var requestsBeforeOpen = Server.LogEntries.Count;
        var open = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(opening).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        Category(open).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        requestsBeforeOpen.ShouldBeGreaterThan(1);
        Server.LogEntries.Count.ShouldBe(requestsBeforeOpen);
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

    [Fact]
    public async Task TransientServerErrorThenSuccess_ReturnsFoundAfterRetries()
    {
        // arrange
        StubTransientThenSuccess();
        await using var host = BuildProviderHost(ServerBaseUrl);

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Metadata(result).Title.ShouldBe(ExpectedTitle);
        Server.LogEntries.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task Lookup_EmitsOneSpanAndOneDurationWithoutKeyTitleOrImdbId()
    {
        // arrange
        StubFoundByTitleAndYear();
        await using var host = BuildProviderHost(ServerBaseUrl);
        _ = EnrichmentMetrics.EnrichmentDuration;
        using var activities = new SecondaryActivityCapture(
            TelemetryConstants.ActivitySourceName,
            "System.Net.Http");
        using var metrics = new SecondaryMetricCapture(DurationInstrumentName);
        using var ambient = new Activity("contract.ambient").Start();

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Metadata(result).Title.ShouldBe(ExpectedTitle);
        var spans = activities.LookupSpans(ambient.TraceId.ToHexString());
        spans.Count.ShouldBe(1);
        spans[0].Source.Name.ShouldBe(TelemetryConstants.ActivitySourceName);
        spans[0].ParentId.ShouldBe(ambient.Id);
        spans[0].GetTagItem(TelemetryConstants.ErrorType).ShouldBeNull();
        spans[0].Status.ShouldBe(ActivityStatusCode.Unset);
        var duration = SingleProviderDuration(metrics.Measurements);
        duration.Instrument.Name.ShouldBe(DurationInstrumentName);
        duration.Instrument.Meter.Name.ShouldBe(ApplicationMeterName);
        duration.Instrument.ShouldBeOfType<Histogram<double>>().Unit.ShouldBe("s");
        duration.Tags.ShouldHaveSingleItem().Key.ShouldBe(TelemetryConstants.ProviderTagName);
        var corpus = string.Join("\n", activities.Activities.SelectMany(Fragments));
        corpus.ShouldNotContain(FakeApiKey);
        corpus.ShouldNotContain(Uri.EscapeDataString(FakeApiKey));
        corpus.ShouldNotContain(ExpectedTitle);
        corpus.ShouldNotContain(ExpectedImdbId);
    }

    [Fact]
    public async Task FailedLookup_TagsTheSpanWithTheFailureCategoryAndRecordsOneDuration()
    {
        // arrange
        StubStatus(500);
        await using var host = BuildProviderHost(ServerBaseUrl);
        using var activities = new SecondaryActivityCapture(TelemetryConstants.ActivitySourceName);
        using var metrics = new SecondaryMetricCapture(DurationInstrumentName);
        using var ambient = new Activity("contract.failed.ambient").Start();

        // act
        var result = await ResolveProvider(host)
            .FindAsync(ByTitle, TestContext.Current.CancellationToken);

        // assert
        Category(result).ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
        var span = activities.LookupSpans(ambient.TraceId.ToHexString()).ShouldHaveSingleItem();
        span.GetTagItem(TelemetryConstants.ErrorType)
            .ShouldBe(EnrichmentFailureCategory.ProviderUnavailable.Code);
        span.Status.ShouldBe(ActivityStatusCode.Error);
        var duration = SingleProviderDuration(metrics.Measurements);
        duration.Instrument.Name.ShouldBe(DurationInstrumentName);
    }

    [Fact]
    public async Task AcrossOutcomes_NeverExposesTheKeyTitleOrImdbIdInTelemetry()
    {
        // arrange
        using var activities = new SecondaryActivityCapture(
            TelemetryConstants.ActivitySourceName,
            "System.Net.Http");

        // act
        await Exercise(StubFoundByImdbId, ByImdbId);
        Server.Reset();
        await Exercise(StubUnauthorized, ByTitle);
        Server.Reset();
        await Exercise(() => StubStatus(500), ByTitle);

        // assert
        var corpus = string.Join("\n", activities.Activities.SelectMany(Fragments));
        corpus.ShouldNotContain(FakeApiKey);
        corpus.ShouldNotContain(Uri.EscapeDataString(FakeApiKey));
        corpus.ShouldNotContain(ExpectedTitle);
        var lookupCorpus = string.Join("\n", activities.Activities
            .Where(activity => string.Equals(
                activity.Source.Name,
                TelemetryConstants.ActivitySourceName,
                StringComparison.Ordinal))
            .SelectMany(Fragments));
        lookupCorpus.ShouldNotContain(ExpectedImdbId);

        async Task Exercise(Action stub, MetadataLookup lookup)
        {
            stub();
            await using var host = BuildProviderHost(ServerBaseUrl);
            _ = await ResolveProvider(host)
                .FindAsync(lookup, TestContext.Current.CancellationToken);
        }
    }

    private MetadataLookup ByTitle => new(ExpectedTitle, null);

    private MetadataLookup ByTitleAndYear => new(ExpectedTitle, new ReleaseYear(ExpectedYear, FixedNow));

    private MetadataLookup ByImdbId => new(ExpectedTitle, null, new ImdbId(ExpectedImdbId));

    private static MovieMetadata Metadata(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Found>().Metadata;

    private static EnrichmentFailureCategory Category(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Failed>().Category;

    private CapturedMeasurement SingleProviderDuration(IEnumerable<CapturedMeasurement> measurements) =>
        measurements
            .Where(measurement => measurement.Tags.Any(tag =>
                string.Equals(tag.Key, TelemetryConstants.ProviderTagName, StringComparison.Ordinal)
                && string.Equals(tag.Value?.ToString(), ProviderTagValue, StringComparison.Ordinal)))
            .ShouldHaveSingleItem();

    private static Dictionary<string, string?> BreakerOverrides() =>
        new(StringComparer.Ordinal)
        {
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.MinimumThroughput)}"] = "2",
        };

    private static Uri UnreachableBaseUrl()
    {
        var server = LoopbackWireMock.Start();
        var url = new Uri(server.Urls[0]);
        server.Stop();
        server.Dispose();
        return url;
    }

    private async Task<HealthReportEntry> CheckHealthAsync(IServiceProvider host) =>
        (await host.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(check => check.Name == HealthCheckName, TestContext.Current.CancellationToken))
        .Entries[HealthCheckName];

    private static IEnumerable<string> Fragments(Activity activity)
    {
        yield return activity.DisplayName;
        yield return activity.OperationName;
        yield return activity.StatusDescription ?? string.Empty;
        foreach (var tag in activity.TagObjects)
        {
            yield return tag.Key;
            yield return tag.Value?.ToString() ?? string.Empty;
        }

        foreach (var activityEvent in activity.Events)
        {
            yield return activityEvent.Name;
            foreach (var tag in activityEvent.Tags)
            {
                yield return tag.Key;
                yield return tag.Value?.ToString() ?? string.Empty;
            }
        }
    }
}
