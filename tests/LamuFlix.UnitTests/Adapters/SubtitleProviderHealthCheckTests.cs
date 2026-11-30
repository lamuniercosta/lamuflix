using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Adapters;

public sealed class SubtitleProviderHealthCheckTests
{
    private const string SentinelKey = "sentinel-subtitle-api-key";

    [Fact]
    public async Task CheckHealthAsync_DefaultConfiguration_ReportsDisabledOrUnconfigured()
    {
        // arrange
        var healthCheck = CreateHealthCheck(new SubtitlesOptions(), new SubtitleProviderOptions());

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
        (result.Description ?? string.Empty).ShouldNotContain(SentinelKey);
    }

    [Fact]
    public async Task CheckHealthAsync_SaveEnabledButNoLanguages_ReportsDisabledOrUnconfigured()
    {
        // arrange
        var healthCheck = CreateHealthCheck(
            new SubtitlesOptions { SaveEnabled = true },
            ConfiguredProvider());

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
    }

    [Fact]
    public async Task CheckHealthAsync_EnabledWithMissingApiKey_ReportsDisabledOrUnconfigured()
    {
        // arrange
        var provider = ConfiguredProvider() with { ApiKey = string.Empty };
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), provider);

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
    }

    [Theory]
    [InlineData("UserAgent")]
    [InlineData("BaseUrl")]
    public async Task CheckHealthAsync_EnabledWithBlankCredentialField_ReportsDisabledOrUnconfigured(string field)
    {
        // arrange
        var provider = ConfiguredProvider();
        provider = field switch
        {
            "UserAgent" => provider with { UserAgent = "  " },
            "BaseUrl" => provider with { BaseUrl = string.Empty },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown credential field."),
        };
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), provider);

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
    }

    [Theory]
    [InlineData("DownloadAllowedHosts")]
    [InlineData("MaxDownloadBytes")]
    [InlineData("RequestTimeout")]
    public async Task CheckHealthAsync_EnabledWithMissingBound_ReportsDisabledOrUnconfigured(string field)
    {
        // arrange
        var provider = ConfiguredProvider();
        provider = field switch
        {
            "DownloadAllowedHosts" => provider with { DownloadAllowedHosts = [] },
            "MaxDownloadBytes" => provider with { MaxDownloadBytes = 0 },
            "RequestTimeout" => provider with { RequestTimeout = TimeSpan.Zero },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown bound field."),
        };
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), provider);

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
    }

    [Fact]
    public async Task CheckHealthAsync_LinkHostOutsideTheDownloadAllowlist_ReportsDisabledOrUnconfigured()
    {
        // arrange
        var provider = ConfiguredProvider() with { DownloadLinkHost = "www.opensubtitles.com" };
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), provider);

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleDisabledOrUnconfiguredState);
    }

    [Fact]
    public async Task CheckHealthAsync_FullyConfigured_ReportsReadyAndNeverUnhealthy()
    {
        // arrange
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), ConfiguredProvider());

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        AcquisitionState(result).ShouldBe(TelemetryConstants.SubtitleReadyState);
    }

    [Fact]
    public async Task CheckHealthAsync_MetadataNeverLeaksTheApiKey()
    {
        // arrange
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), ConfiguredProvider());

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        var serialized = string.Join(
            '|',
            result.Data.Select(entry => $"{entry.Key}={entry.Value}"));
        serialized.ShouldNotContain(SentinelKey);
        (result.Description ?? string.Empty).ShouldNotContain(SentinelKey);
    }

    [Fact]
    public async Task CheckHealthAsync_UnobservedProviders_ReportEnabledConfiguredAndUnobservedInOrder()
    {
        // arrange
        var disabled = new SubtitleProviderConfiguration(
            "Alpha", Enabled: false, Configured: true, UnsafeBaseUrl: false, Capabilities(), TimeSpan.Zero);
        var missingKey = new SubtitleProviderConfiguration(
            "Beta", Enabled: true, Configured: false, UnsafeBaseUrl: false, Capabilities(), TimeSpan.Zero);
        var healthCheck = CreateHealthCheck(
            EnabledSubtitles(),
            ConfiguredProvider(),
            CreateLookup(
                ["Beta", "Alpha", "Gamma"],
                configurations:
                [
                    Usable("Gamma"),
                    disabled,
                    missingKey,
                ]));

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        var rows = Rows(result);
        rows.Select(row => row[SubtitleProviderHealthCheck.ProviderIdKey]).ShouldBe(["Beta", "Alpha", "Gamma"]);
        rows[0][SubtitleProviderHealthCheck.EnabledKey].ShouldBe(true);
        rows[0][SubtitleProviderHealthCheck.ConfiguredKey].ShouldBe(false);
        rows[1][SubtitleProviderHealthCheck.EnabledKey].ShouldBe(false);
        rows[1][SubtitleProviderHealthCheck.ConfiguredKey].ShouldBe(true);
        rows[2][SubtitleProviderHealthCheck.EnabledKey].ShouldBe(true);
        rows[2][SubtitleProviderHealthCheck.ConfiguredKey].ShouldBe(true);
        rows.ShouldAllBe(row =>
            Equals(row[SubtitleProviderHealthCheck.LastStateKey], SubtitleProviderHealthCheck.UnobservedCode)
            && Equals(row[SubtitleProviderHealthCheck.LastReasonKey], SubtitleProviderHealthCheck.UnobservedCode)
            && Equals(row[SubtitleProviderHealthCheck.LastObservedAtUtcKey], SubtitleProviderHealthCheck.UnobservedCode));
    }

    [Fact]
    public async Task CheckHealthAsync_LastCompletedOutcomeWinsWithTimeProviderTimestamp()
    {
        // arrange
        var start = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var lookup = CreateLookup(["OpenSubtitles"], clock, [Usable("OpenSubtitles")]);
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), ConfiguredProvider(), lookup);
        lookup.Observe(
            "OpenSubtitles",
            new SubtitleProviderOutcome("OpenSubtitles", SubtitleProviderState.Ok, SubtitleProviderReason.Ok));
        clock.Advance(TimeSpan.FromMinutes(1));
        lookup.Observe(
            "OpenSubtitles",
            new SubtitleProviderOutcome(
                "OpenSubtitles", SubtitleProviderState.Failed, SubtitleProviderReason.ProviderUnavailable));

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        var row = Rows(result).Single();
        row[SubtitleProviderHealthCheck.LastStateKey].ShouldBe("failed");
        row[SubtitleProviderHealthCheck.LastReasonKey].ShouldBe("provider_unavailable");
        row[SubtitleProviderHealthCheck.LastObservedAtUtcKey].ShouldBe(
            (start + TimeSpan.FromMinutes(1)).ToString("O", CultureInfo.InvariantCulture));
        result.Status.ShouldNotBe(HealthStatus.Unhealthy);
    }

    [Fact]
    public async Task CheckHealthAsync_OffAndFailedProvidersNeverExposeRawErrorsOrSecrets()
    {
        // arrange
        const string rawError = "HTTP 500 upstream at https://secret.example.invalid/?key=sentinel-subtitle-api-key";
        var off = new SubtitleProviderConfiguration(
            "Alpha", Enabled: false, Configured: true, UnsafeBaseUrl: false, Capabilities(), TimeSpan.Zero);
        var lookup = CreateLookup(["Alpha", "Beta"], configurations: [off, Usable("Beta")]);
        lookup.Observe(
            "Alpha",
            new SubtitleProviderOutcome("Alpha", SubtitleProviderState.Off, SubtitleProviderReason.Off));
        lookup.Observe(
            "Beta",
            new SubtitleProviderOutcome("Beta", SubtitleProviderState.Failed, SubtitleProviderReason.ProviderUnavailable));
        var healthCheck = CreateHealthCheck(new SubtitlesOptions(), ConfiguredProvider(), lookup);

        // act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // assert
        result.Status.ShouldBe(HealthStatus.Healthy);
        var serialized = string.Join(
            '|',
            result.Data.Select(entry => $"{entry.Key}={entry.Value}"));
        serialized.ShouldNotContain(SentinelKey);
        serialized.ShouldNotContain(rawError);
        serialized.ShouldNotContain("https://");
        Rows(result).Select(row => row[SubtitleProviderHealthCheck.LastStateKey]).ShouldBe(["off", "failed"]);
    }

    [Fact]
    public async Task CheckHealthAsync_WithNullContext_ThrowsArgumentNullException()
    {
        // arrange
        var healthCheck = CreateHealthCheck(EnabledSubtitles(), ConfiguredProvider());

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => healthCheck.CheckHealthAsync(null!, TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    private static string? AcquisitionState(HealthCheckResult result) =>
        result.Data.TryGetValue(TelemetryConstants.SubtitleAcquisitionStateTagName, out var value)
            // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract // health data may carry a null value at runtime
            ? value?.ToString()
            : null;

    private static IReadOnlyList<IReadOnlyDictionary<string, object>> Rows(HealthCheckResult result) =>
        (IReadOnlyList<IReadOnlyDictionary<string, object>>)result.Data[SubtitleProviderHealthCheck.ProvidersDataKey];

    private static IReadOnlyList<SubtitleSearchInputKind> Capabilities() => [SubtitleSearchInputKind.MovieHash];

    private static SubtitleProviderConfiguration Usable(string providerId) =>
        SubtitleProviderConfiguration.Usable(providerId, Capabilities(), TimeSpan.Zero, TimeSpan.FromSeconds(5));

    private static SubtitleProviderLookup CreateLookup(
        IReadOnlyList<string> order,
        TimeProvider? clock = null,
        IReadOnlyList<SubtitleProviderConfiguration>? configurations = null)
    {
        var rows = configurations ?? [Usable("OpenSubtitles")];
        return new SubtitleProviderLookup(
            rows.Select(row => (ISubtitleProvider)new StubProvider(row.ProviderId)),
            rows,
            order,
            clock ?? TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
    }

    private static SubtitlesOptions EnabledSubtitles() =>
        new() { SaveEnabled = true, PreferredLanguages = ["en"] };

    private static SubtitleProviderOptions ConfiguredProvider() =>
        new()
        {
            ApiKey = SentinelKey,
            UserAgent = "LamuFlix/test",
            BaseUrl = "https://api.opensubtitles.com",
            DownloadAllowedHosts = ["dl.opensubtitles.org"],
            DownloadLinkHost = "dl.opensubtitles.org",
            MaxDownloadBytes = 1024,
            RequestTimeout = TimeSpan.FromSeconds(5),
        };

    private static IHealthCheck CreateHealthCheck(
        SubtitlesOptions subtitles,
        SubtitleProviderOptions provider,
        SubtitleProviderLookup? lookup = null) =>
        new SubtitleProviderHealthCheck(
            Microsoft.Extensions.Options.Options.Create(subtitles),
            Microsoft.Extensions.Options.Options.Create(provider),
            lookup ?? CreateLookup(["OpenSubtitles"]));

    private sealed class StubProvider(string providerId) : ISubtitleProvider
    {
        public string ProviderId { get; } = providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => Capabilities();

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }
}
