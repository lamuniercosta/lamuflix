using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Adapters;

public static class SubtitleProviderServiceCollectionExtensions
{
    public static IServiceCollection AddSubtitleProvider(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOutboundHttpClientGuard();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<SubtitleLinkHostRefusals>();
        services
            .AddHttpClient<ISubtitleProvider, OpenSubtitlesSubtitleProvider>()
            .UseSocketsHttpHandler(static (handler, _) => handler.AllowAutoRedirect = false)
            .AddHttpMessageHandler(static () => new OutboundHttpClientDefaultsExtensions.OutboundSubtitleRequestMarkerHandler())
            .AddHttpMessageHandler(static serviceProvider => new SubtitleRequestPolicyHandler(
                BuildPolicy(serviceProvider.GetRequiredService<IConfiguration>())))
            .ConfigureHttpClient(static client => client.Timeout = System.Threading.Timeout.InfiniteTimeSpan);

        services.TryAddSingleton<SubtitleProviderLookup>(static serviceProvider => BuildLookup(serviceProvider));
        services.AddHealthChecks().AddCheck<SubtitleProviderHealthCheck>("subtitle-provider");

        return services;
    }

    private static SubtitleRequestPolicy BuildPolicy(IConfiguration configuration)
    {
        var settings = configuration.GetSection(SubtitleProviderOptions.SectionName)
            .Get<SubtitleProviderOptions>() ?? new SubtitleProviderOptions();
        return new SubtitleRequestPolicy(
            OpenSubtitlesSubtitleProvider.ProviderName,
            settings.DownloadAllowedHosts,
            AllowsPlainHttp: false,
            settings.AllowPlainHttp,
            UsesCredentials: true,
            HasCredentialConfiguration: !string.IsNullOrWhiteSpace(settings.ApiKey),
            IsHttpsOnly: true);
    }

    private static SubtitleProviderLookup BuildLookup(IServiceProvider serviceProvider)
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var providers = serviceProvider.GetServices<ISubtitleProvider>().ToArray();
        var configurations = new List<SubtitleProviderConfiguration>(providers.Length);
        foreach (var provider in providers)
        {
            var section = configuration.GetSection(
                $"{SubtitlesOptions.SectionName}:{provider.ProviderId}");
            var settings = section.Get<SubtitleProviderOptions>() ?? new SubtitleProviderOptions();
            configurations.Add(Classify(provider, settings));
        }

        var order = configuration
            .GetSection($"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}")
            .Get<string[]>() ?? [];

        return new SubtitleProviderLookup(
            providers,
            configurations,
            order,
            serviceProvider.GetRequiredService<TimeProvider>(),
            serviceProvider.GetRequiredService<ILogger<SubtitleProviderLookup>>());
    }

    private static SubtitleProviderConfiguration Classify(
        ISubtitleProvider provider,
        SubtitleProviderOptions settings)
    {
        var configured = !string.IsNullOrWhiteSpace(settings.ApiKey)
            && !string.IsNullOrWhiteSpace(settings.UserAgent)
            && !string.IsNullOrWhiteSpace(settings.BaseUrl)
            && settings.DownloadAllowedHosts.Length > 0
            && SubtitleProviderOptionsValidator.IsLinkHostAllowed(settings)
            && settings.MaxDownloadBytes > 0
            && settings.RequestTimeout > TimeSpan.Zero
            && settings.MinimumRequestGap >= TimeSpan.Zero;

        return new SubtitleProviderConfiguration(
            provider.ProviderId,
            settings.Enabled,
            configured,
            IsUnsafeBaseUrl(settings, provider),
            provider.DeclaredCapabilities.Count == 0 ? SubtitleSearchCapabilities.All : provider.DeclaredCapabilities,
            settings.MinimumRequestGap < TimeSpan.Zero ? TimeSpan.Zero : settings.MinimumRequestGap,
            settings.RequestTimeout);
    }

    private static bool IsUnsafeBaseUrl(SubtitleProviderOptions settings, ISubtitleProvider provider)
    {
        if (string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            return false;
        }

        if (settings.AllowPlainHttp
            && provider.IsCredentialFree
            && string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            return false;
        }

        return !IsHttpsBaseUrl(settings.BaseUrl);
    }

    private static bool IsHttpsBaseUrl(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var parsed)
        && parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
