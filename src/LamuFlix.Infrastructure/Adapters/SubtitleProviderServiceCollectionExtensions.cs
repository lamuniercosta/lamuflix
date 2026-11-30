using System;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
            .ConfigureHttpClient(static client => client.Timeout = System.Threading.Timeout.InfiniteTimeSpan);

        services.AddHealthChecks().AddCheck<SubtitleProviderHealthCheck>("subtitle-provider");

        return services;
    }
}
