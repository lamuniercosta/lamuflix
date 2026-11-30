using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LamuFlix.Infrastructure.Adapters;

internal sealed class SubtitleProviderHealthCheck(
    IOptions<SubtitlesOptions> subtitlesOptions,
    IOptions<SubtitleProviderOptions> providerOptions,
    SubtitleProviderLookup lookup) : IHealthCheck
{
    internal const string ProvidersDataKey = "lamuflix.subtitle.providers";
    internal const string ProviderIdKey = "providerId";
    internal const string EnabledKey = "enabled";
    internal const string ConfiguredKey = "configured";
    internal const string LastStateKey = "lastState";
    internal const string LastReasonKey = "lastReason";
    internal const string LastObservedAtUtcKey = "lastObservedAtUtc";
    internal const string UnobservedCode = "unobserved";

    private const string ReadyDescription =
        "Subtitle acquisition settings are present; provider reachability is not asserted.";

    private const string DisabledOrUnconfiguredDescription =
        "Subtitle acquisition is disabled or unconfigured; existing sidecar serving is unaffected.";

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var ready = IsReady();
        var state = ready ? TelemetryConstants.SubtitleReadyState : TelemetryConstants.SubtitleDisabledOrUnconfiguredState;
        var description = ready ? ReadyDescription : DisabledOrUnconfiguredDescription;
        var data = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [TelemetryConstants.SubtitleAcquisitionStateTagName] = state,
            [ProvidersDataKey] = BuildProviderRows(),
        };
        return Task.FromResult(HealthCheckResult.Healthy(description, data));
    }

    private IReadOnlyList<IReadOnlyDictionary<string, object>> BuildProviderRows()
    {
        var rows = new List<IReadOnlyDictionary<string, object>>(lookup.Providers.Count);
        foreach (var registration in lookup.Providers)
        {
            var observation = registration.LastObservation;
            var outcome = observation?.Outcome;
            rows.Add(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [ProviderIdKey] = registration.ProviderId,
                [EnabledKey] = registration.Availability.Enabled,
                [ConfiguredKey] = registration.Availability.Configured,
                [LastStateKey] = outcome is null ? UnobservedCode : SubtitleProviderOutcomeNames.State(outcome.State),
                [LastReasonKey] = outcome is null ? UnobservedCode : SubtitleProviderOutcomeNames.Reason(outcome.Reason),
                [LastObservedAtUtcKey] = observation?.AtUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                    ?? UnobservedCode,
            });
        }

        return rows;
    }

    private bool IsReady()
    {
        try
        {
            return HasSubtitlesConfigured(subtitlesOptions.Value) && HasProviderConfigured(providerOptions.Value);
        }
        catch (OptionsValidationException)
        {
            return false;
        }
    }

    private static bool HasSubtitlesConfigured(SubtitlesOptions subtitles) =>
        subtitles.SaveEnabled && subtitles.PreferredLanguages.Length > 0;

    private static bool HasProviderConfigured(SubtitleProviderOptions provider) =>
        HasCredentials(provider) && HasBounds(provider);

    private static bool HasCredentials(SubtitleProviderOptions provider) =>
        !string.IsNullOrWhiteSpace(provider.ApiKey)
        && !string.IsNullOrWhiteSpace(provider.UserAgent)
        && !string.IsNullOrWhiteSpace(provider.BaseUrl)
        && provider.DownloadAllowedHosts.Length > 0
        && SubtitleProviderOptionsValidator.IsLinkHostAllowed(provider);

    private static bool HasBounds(SubtitleProviderOptions provider) =>
        provider.MaxDownloadBytes > 0 && provider.RequestTimeout > TimeSpan.Zero;
}
