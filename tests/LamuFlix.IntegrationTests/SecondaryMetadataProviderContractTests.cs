using System;
using System.Collections.Generic;
using System.Globalization;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.DependencyInjection;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SecondaryMetadataProviderCollection.Name)]
public sealed class SecondaryMetadataProviderContractTests : MetadataProviderContractSuite, IClassFixture<SecondaryMetadataProviderProbe>
{
    private const string SearchPath = "/3/search/movie";
    private const string DetailsPath = "/3/movie/603";

    private readonly SecondaryMetadataProviderProbe probe;

    public SecondaryMetadataProviderContractTests(SecondaryMetadataProviderProbe probe) => this.probe = probe;

    protected override string ExpectedTitle => "The Matrix";

    protected override string ExpectedImdbId => "tt0133093";

    protected override int ExpectedYear => 1999;

    protected override string FakeApiKey => "contract-fake-tmdb-key";

    protected override string ExpectedKeyAdvice => "Check the TMDb API key configuration.";

    protected override string ProviderTagValue => TelemetryConstants.TmdbProviderName;

    protected override string HealthCheckName => SecondaryMetadataProviderProbe.CheckName;

    protected override ServiceProvider BuildProviderHost(
        Uri baseUrl,
        IDictionary<string, string?>? overrides = null)
    {
        var settings = overrides is null
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : new Dictionary<string, string?>(overrides, StringComparer.Ordinal);
        settings[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = "true";
        settings[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = FakeApiKey;
        settings[$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] =
            new Uri(baseUrl, "3").ToString();
        return probe.BuildServices(settings);
    }

    protected override IMetadataProvider ResolveProvider(ServiceProvider host) =>
        host.GetRequiredService<TmdbMetadataProvider>();

    protected override void StubFoundByTitleAndYear()
    {
        StubPath(SearchPath, 200, SecondaryMetadataProviderProbe.Fixture("Search", "found.json"));
        StubDetails();
    }

    protected override void StubFoundByImdbId()
    {
        StubPath(
            string.Concat("/3/find/", ExpectedImdbId),
            200,
            SecondaryMetadataProviderProbe.Fixture("Find", "found.json"));
        StubDetails();
    }

    protected override void StubNotFound() =>
        StubPath(SearchPath, 200, SecondaryMetadataProviderProbe.Fixture("Search", "empty.json"));

    protected override void StubStatus(
        int statusCode,
        TimeSpan? retryAfter = null,
        TimeSpan? delay = null)
    {
        var response = Response.Create().WithStatusCode(statusCode).WithBody(string.Empty);
        if (retryAfter is not null)
        {
            response = response.WithHeader(
                "Retry-After",
                ((int)retryAfter.Value.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        }

        if (delay is not null)
        {
            response = response.WithDelay(delay.Value);
        }

        Server.Given(Request.Create().WithPath(SearchPath).UsingGet()).RespondWith(response);
    }

    protected override void StubUnauthorized() =>
        StubPath(SearchPath, 401, string.Empty);

    protected override void StubTransientThenSuccess()
    {
        Server.Given(Request.Create().WithPath(SearchPath).UsingGet())
            .InScenario("contract-transient")
            .WillSetStateTo("recovered")
            .RespondWith(Response.Create().WithStatusCode(503));
        Server.Given(Request.Create().WithPath(SearchPath).UsingGet())
            .InScenario("contract-transient")
            .WhenStateIs("recovered")
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(SecondaryMetadataProviderProbe.Fixture("Search", "found.json")));
        StubDetails();
    }

    protected override void StubRetryAfterThenSuccess()
    {
        Server.Given(Request.Create().WithPath(SearchPath).UsingGet())
            .InScenario("contract-throttled")
            .WillSetStateTo("allowed")
            .RespondWith(Response.Create().WithStatusCode(429).WithHeader("Retry-After", "1"));
        Server.Given(Request.Create().WithPath(SearchPath).UsingGet())
            .InScenario("contract-throttled")
            .WhenStateIs("allowed")
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(SecondaryMetadataProviderProbe.Fixture("Search", "found.json")));
        StubDetails();
    }

    private void StubDetails() =>
        StubPath(DetailsPath, 200, SecondaryMetadataProviderProbe.Fixture("Details", "found.json"));

    private void StubPath(string path, int statusCode, string body) =>
        Server.Given(Request.Create().WithPath(path).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(statusCode).WithBody(body));
}
