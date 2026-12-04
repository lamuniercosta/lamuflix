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

[Collection(MetadataProviderCollection.Name)]
public sealed class MetadataProviderContractTests : MetadataProviderContractSuite, IClassFixture<MetadataProviderProbe>
{
    private const string FoundBodyMarker = "solaris-found-runtime";
    private const string NotFoundBodyMarker = "not-found";

    private readonly MetadataProviderProbe probe;

    public MetadataProviderContractTests(MetadataProviderProbe probe) => this.probe = probe;

    protected override string ExpectedTitle => "Solaris";

    protected override string ExpectedImdbId => "tt0069293";

    protected override int ExpectedYear => 1972;

    protected override string FakeApiKey => "contract-fake-omdb-key";

    protected override string ExpectedKeyAdvice => "Check the OMDb API key configuration.";

    protected override string ProviderTagValue => TelemetryConstants.OmdbProviderName;

    protected override string HealthCheckName => MetadataProviderProbe.CheckName;

    protected override ServiceProvider BuildProviderHost(
        Uri baseUrl,
        IDictionary<string, string?>? overrides = null)
    {
        var settings = overrides is null
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : new Dictionary<string, string?>(overrides, StringComparer.Ordinal);
        settings[$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.ApiKey)}"] = FakeApiKey;
        settings[$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}"] = baseUrl.ToString();
        return probe.BuildServices(settings);
    }

    protected override IMetadataProvider ResolveProvider(ServiceProvider host) =>
        host.GetRequiredService<OmdbMetadataProvider>();

    protected override void StubFoundByTitleAndYear() => StubBody(FoundBodyMarker);

    protected override void StubFoundByImdbId() => StubBody(FoundBodyMarker);

    protected override void StubNotFound() => StubBody(NotFoundBodyMarker);

    protected override void StubStatus(
        int statusCode,
        TimeSpan? retryAfter = null,
        TimeSpan? delay = null)
    {
        var response = Response.Create().WithStatusCode(statusCode);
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

        Server.Given(Request.Create().UsingGet()).RespondWith(response);
    }

    protected override void StubUnauthorized() =>
        Server.Given(Request.Create().UsingGet())
            .RespondWith(Response.Create().WithStatusCode(401).WithBody("{}"));

    protected override void StubTransientThenSuccess()
    {
        Server.Given(Request.Create().UsingGet())
            .InScenario("contract-transient")
            .WillSetStateTo("recovered")
            .RespondWith(Response.Create().WithStatusCode(503));
        Server.Given(Request.Create().UsingGet())
            .InScenario("contract-transient")
            .WhenStateIs("recovered")
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("omdb", FoundBodyMarker)));
    }

    protected override void StubRetryAfterThenSuccess()
    {
        Server.Given(Request.Create().UsingGet())
            .InScenario("contract-throttled")
            .WillSetStateTo("allowed")
            .RespondWith(Response.Create().WithStatusCode(429).WithHeader("Retry-After", "1"));
        Server.Given(Request.Create().UsingGet())
            .InScenario("contract-throttled")
            .WhenStateIs("allowed")
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("omdb", FoundBodyMarker)));
    }

    private void StubBody(string bodyName) =>
        Server.Given(Request.Create().UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("omdb", bodyName)));
}
