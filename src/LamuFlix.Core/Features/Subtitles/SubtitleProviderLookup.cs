using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Core.Features.Subtitles;

// ReSharper disable NotAccessedPositionalProperty.Global - Snapshot records retain classification inputs for diagnostics; operability reads via IsUsable, State, and Reason.
public sealed record SubtitleProviderConfiguration(
    string ProviderId,
    bool Enabled,
    bool Configured,
    bool UnsafeBaseUrl,
    IReadOnlyList<SubtitleSearchInputKind> Capabilities,
    TimeSpan MinimumRequestGap,
    TimeSpan RequestTimeout = default,
    bool HasCredential = true,
    bool KeyedInvalidIsUnusable = false)
{
    public static SubtitleProviderConfiguration Usable(
        string providerId,
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        TimeSpan minimumRequestGap,
        TimeSpan requestTimeout = default) =>
        new(providerId, Enabled: true, Configured: true, UnsafeBaseUrl: false, capabilities, minimumRequestGap, requestTimeout);

    public static SubtitleProviderConfiguration Unsafe(
        string providerId,
        IReadOnlyList<SubtitleSearchInputKind> capabilities) =>
        new(providerId, Enabled: true, Configured: true, UnsafeBaseUrl: true, capabilities, TimeSpan.Zero);
}

public sealed record SubtitleProviderAvailability(
    string ProviderId,
    bool Enabled,
    bool Configured,
    bool UnsafeBaseUrl,
    IReadOnlyList<SubtitleSearchInputKind> Capabilities,
    TimeSpan MinimumRequestGap,
    TimeSpan RequestTimeout,
    SubtitleProviderState State,
    SubtitleProviderReason Reason)
{
    public bool IsUsable => State == SubtitleProviderState.Ok;
}

// ReSharper disable once NotAccessedPositionalProperty.Global - Observation timestamp retained for diagnostics; LastObservation exposes the whole observation.
public readonly record struct SubtitleProviderObservation(SubtitleProviderOutcome Outcome, DateTimeOffset AtUtc);
// ReSharper restore NotAccessedPositionalProperty.Global

public sealed class SubtitleProviderRegistration(
    ISubtitleProvider provider,
    SubtitleProviderAvailability availability,
    TimeProvider timeProvider)
{
    private readonly SemaphoreSlim spacingGate = new(1, 1);
    private readonly object stateLock = new();
    private DateTimeOffset nextAllowedUtc;
    private SubtitleProviderObservation? observation;

    public string ProviderId => Availability.ProviderId;

    public ISubtitleProvider Provider { get; } = provider;

    public SubtitleProviderAvailability Availability { get; } = availability;

    public SubtitleProviderObservation? LastObservation
    {
        get
        {
            lock (stateLock)
            {
                return observation;
            }
        }
    }

    public async Task ReserveAsync(CancellationToken cancellationToken)
    {
        await spacingGate.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                var now = timeProvider.GetUtcNow();
                var remaining = nextAllowedUtc - now;
                if (remaining <= TimeSpan.Zero)
                {
                    nextAllowedUtc = now + Availability.MinimumRequestGap;
                    return;
                }

                await Task.Delay(remaining, timeProvider, cancellationToken);
            }
        }
        finally
        {
            spacingGate.Release();
        }
    }

    public void Observe(SubtitleProviderOutcome outcome, DateTimeOffset atUtc)
    {
        lock (stateLock)
        {
            observation = new SubtitleProviderObservation(outcome, atUtc);
        }
    }
}

public class SubtitleProviderLookup
{
    private readonly IReadOnlyList<SubtitleProviderRegistration> ordered;
    private readonly Dictionary<string, SubtitleProviderRegistration> byId;
    private readonly TimeProvider timeProvider;

    public SubtitleProviderLookup(
        IEnumerable<ISubtitleProvider> providers,
        IReadOnlyList<SubtitleProviderConfiguration> configurations,
        IReadOnlyList<string> providerOrder,
        TimeProvider timeProvider,
        ILogger<SubtitleProviderLookup> logger)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(configurations);
        ArgumentNullException.ThrowIfNull(providerOrder);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        var configured = new Dictionary<string, SubtitleProviderConfiguration>(StringComparer.Ordinal);
        foreach (var configuration in configurations)
        {
            configured[configuration.ProviderId] = configuration;
        }
        var registrations = new Dictionary<string, SubtitleProviderRegistration>(StringComparer.Ordinal);
        foreach (var provider in providers)
        {
            var providerId = provider.ProviderId;
            if (string.IsNullOrWhiteSpace(providerId))
            {
                continue;
            }

            var configuration = configured.TryGetValue(providerId, out var found)
                ? found
                : Off(providerId, provider.DeclaredCapabilities);
            registrations[providerId] = new SubtitleProviderRegistration(
                provider,
                Classify(configuration, provider.DeclaredCapabilities, logger),
                timeProvider);
        }

        byId = registrations;
        this.timeProvider = timeProvider;
        ordered = Order(registrations, providerOrder, logger);
    }

    public virtual IReadOnlyList<SubtitleProviderRegistration> Providers => ordered;

    public bool TryGet(string providerId, [NotNullWhen(true)] out SubtitleProviderRegistration? registration) =>
        byId.TryGetValue(providerId, out registration);

    public Task ReserveAsync(string providerId, CancellationToken cancellationToken)
    {
        if (!byId.TryGetValue(providerId, out var registration))
        {
            return Task.CompletedTask;
        }

        return registration.ReserveAsync(cancellationToken);
    }

    public void Observe(string providerId, SubtitleProviderOutcome outcome)
    {
        if (byId.TryGetValue(providerId, out var registration))
        {
            registration.Observe(outcome, timeProvider.GetUtcNow());
        }
    }

    public SubtitleProviderObservation? LastObservation(string providerId) =>
        byId.TryGetValue(providerId, out var registration) ? registration.LastObservation : null;

    private static SubtitleProviderConfiguration Off(
        string providerId,
        IReadOnlyList<SubtitleSearchInputKind> capabilities) =>
        new(providerId, Enabled: false, Configured: false, UnsafeBaseUrl: false, capabilities, TimeSpan.Zero);

    private static SubtitleProviderAvailability Classify(
        SubtitleProviderConfiguration configuration,
        IReadOnlyList<SubtitleSearchInputKind> declaredCapabilities,
        ILogger<SubtitleProviderLookup> logger)
    {
        var (state, reason) = !configuration.Enabled
            ? (SubtitleProviderState.Off, SubtitleProviderReason.Off)
            : configuration.UnsafeBaseUrl
                ? (SubtitleProviderState.Unusable, SubtitleProviderReason.UnsafeBaseUrl)
                : !configuration.Configured
                    ? ClassifyUnconfigured(configuration)
                    : (SubtitleProviderState.Ok, SubtitleProviderReason.Ok);

        if (state == SubtitleProviderState.Unusable)
        {
            logger.LogWarning("Subtitle provider {ProviderId} classified unsafe_base_url", configuration.ProviderId);
        }

        return new SubtitleProviderAvailability(
            configuration.ProviderId,
            configuration.Enabled,
            configuration.Configured,
            configuration.UnsafeBaseUrl,
            declaredCapabilities,
            configuration.MinimumRequestGap,
            configuration.RequestTimeout,
            state,
            reason);
    }

    private static (SubtitleProviderState State, SubtitleProviderReason Reason) ClassifyUnconfigured(
        SubtitleProviderConfiguration configuration) =>
        !configuration.HasCredential && configuration.KeyedInvalidIsUnusable
            ? (SubtitleProviderState.Off, SubtitleProviderReason.Off)
            : configuration.HasCredential && configuration.KeyedInvalidIsUnusable
                ? (SubtitleProviderState.Unusable, SubtitleProviderReason.ProviderNotConfigured)
                : (SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured);

    private static IReadOnlyList<SubtitleProviderRegistration> Order(
        IReadOnlyDictionary<string, SubtitleProviderRegistration> registrations,
        IReadOnlyList<string> providerOrder,
        ILogger<SubtitleProviderLookup> logger)
    {
        var ordered = new List<SubtitleProviderRegistration>(registrations.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in providerOrder)
        {
            TryAppendOrdered(ordered, seen, registrations, name, logger);
        }

        AppendUnlisted(ordered, seen, registrations);
        return ordered;
    }

    private static void TryAppendOrdered(
        List<SubtitleProviderRegistration> ordered,
        HashSet<string> seen,
        IReadOnlyDictionary<string, SubtitleProviderRegistration> registrations,
        string name,
        ILogger<SubtitleProviderLookup> logger)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            logger.LogWarning("Subtitle provider order ignored blank_provider_order");
            return;
        }

        if (!seen.Add(name))
        {
            logger.LogWarning("Subtitle provider order ignored duplicate_provider_order {ProviderId}", name);
            return;
        }

        if (registrations.TryGetValue(name, out var registration))
        {
            ordered.Add(registration);
        }
        else
        {
            logger.LogWarning("Subtitle provider order ignored unknown_provider_order {ProviderId}", name);
        }
    }

    private static void AppendUnlisted(
        List<SubtitleProviderRegistration> ordered,
        HashSet<string> seen,
        IReadOnlyDictionary<string, SubtitleProviderRegistration> registrations)
    {
        foreach (var registration in registrations)
        {
            if (!seen.Contains(registration.Key))
            {
                ordered.Add(registration.Value);
            }
        }
    }
}
