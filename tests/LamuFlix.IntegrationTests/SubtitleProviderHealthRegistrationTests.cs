using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class SubtitleProviderHealthRegistrationTests
{
    private const string SubtitleProviderCheckName = "subtitle-provider";
    private const string LiveRoute = "/health/live";
    private const string ReadyRoute = "/health/ready";

    [Fact]
    public void SubtitleProviderCheck_IsRegisteredUntaggedSoReadinessAndLivenessStayUnchanged()
    {
        // arrange
        using var host = new ApiHostFactory(retainSweeper: false, retainHealthChecks: true);

        // act
        var registrations = host.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value
            .Registrations;

        // assert
        var subtitleProvider = registrations.Single(registration => registration.Name == SubtitleProviderCheckName);
        subtitleProvider.Tags.ShouldBeEmpty();
        registrations
            .Where(registration => registration.Tags.Contains(HealthCheckTags.Ready))
            .Select(registration => registration.Name)
            .ShouldNotContain(SubtitleProviderCheckName);
    }

    [Fact]
    public async Task LiveProbe_WithUnconfiguredAcquisition_StillReturnsOkAndRunsNoDependencyChecks()
    {
        // arrange
        await using var host = new ApiHostFactory(retainSweeper: false, retainHealthChecks: true);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(LiveRoute, TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReadyProbe_WithUnconfiguredAcquisition_ReportsTheOptionalProviderAsHealthy()
    {
        // arrange
        await using var baseHost = new ApiHostFactory(retainSweeper: false, retainHealthChecks: true);
        await using var host = baseHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<HealthCheckServiceOptions>(options =>
            {
                foreach (var registration in options.Registrations
                    .Where(entry => entry.Tags.Contains(HealthCheckTags.Ready))
                    .ToArray())
                {
                    options.Registrations.Remove(registration);
                }
            });
            services.AddHealthChecks().AddCheck(
                "ready-dependency",
                new StubHealthCheck(HealthCheckResult.Healthy()),
                tags: [HealthCheckTags.Ready]);
        }));
        using var client = host.CreateClient();
        var healthChecks = host.Services.GetRequiredService<HealthCheckService>();

        // act
        var providerReport = await healthChecks.CheckHealthAsync(
            registration => registration.Name == SubtitleProviderCheckName,
            TestContext.Current.CancellationToken);
        using var response = await client.GetAsync(ReadyRoute, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        JsonSerializer.Deserialize<JsonElement>(body)
            .GetProperty("status")
            .GetString()
            .ShouldBe(nameof(HealthStatus.Healthy));
        providerReport.Status.ShouldBe(HealthStatus.Healthy);
        providerReport.Entries[SubtitleProviderCheckName].Status.ShouldBe(HealthStatus.Healthy);
        body.ShouldNotContain(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
        body.ShouldNotContain("sentinel");
    }
}
