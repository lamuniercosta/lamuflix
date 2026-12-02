using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Adapters;

internal static class OutboundHttpClientDefaultsExtensions
{
    private const string LoggerCategory = "LamuFlix.Infrastructure.Adapters.OutboundHttpGuard";
    private const string AddressDeniedReason = "AddressDenied";
    private const string ResolutionFailedReason = "ResolutionFailed";
    private const string NoAddressesReason = "NoAddresses";
    private const string DialFailedReason = "DialFailed";
    internal const string E2EOnlyRelaxSubtitlePrivateAddressesKey = "E2E_ALLOW_SUBTITLE_PRIVATE_ADDRESSES";

    internal static IServiceCollection AddOutboundHttpClientGuard(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(GuardDefaultsMarker)))
        {
            return services;
        }

        services.AddSingleton(static _ => new GuardDefaultsMarker());
        services.TryAddSingleton(static provider => new OutboundHttpGuardOptions
        {
            RelaxSubtitlePrivateAddressDenials =
                provider.GetService<IConfiguration>()?.GetValue<bool>(E2EOnlyRelaxSubtitlePrivateAddressesKey) ?? false,
        });
        services.ConfigureHttpClientDefaults(static builder => builder
            .UseSocketsHttpHandler(ConfigureHandler)
            .ConfigureHttpClient(static client =>
            {
                client.DefaultRequestVersion = HttpVersion.Version20;
                client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            }));
        return services;
    }

    private static void ConfigureHandler(SocketsHttpHandler handler, IServiceProvider provider)
    {
        var options = provider.GetRequiredService<OutboundHttpGuardOptions>();
        var logger = provider.GetService<ILoggerFactory>()?.CreateLogger(LoggerCategory);
        handler.UseProxy = false;
        handler.ConnectCallback = (context, token) => ConnectAsync(context, token, options, logger);
    }

    private static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken,
        OutboundHttpGuardOptions options,
        ILogger? logger)
    {
        IPAddress[]? candidates;
        try
        {
            candidates = await options.ResolveAddresses(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Test seam may fail with any exception; cancellation is excluded and must propagate.
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log(logger, ResolutionFailedReason);
            throw new HttpRequestException("Outbound connection address resolution failed.", exception);
        }
#pragma warning restore CA1031

        if (candidates is null || candidates.Length == 0)
        {
            Log(logger, NoAddressesReason);
            throw new HttpRequestException("Outbound connection has no resolved address.");
        }

        var stricter = RequiresStricterPolicy(context) && !options.RelaxSubtitlePrivateAddressDenials;
        var allowed = candidates
            .Where(address => OutboundConnectAddressPolicy.IsAllowed(address, stricter, options.RelaxSubtitlePrivateAddressDenials))
            .Distinct()
            .ToArray();
        if (allowed.Length == 0)
        {
            Log(logger, AddressDeniedReason);
            throw new HttpRequestException("Outbound connection refused by address policy.");
        }

        Exception? failure = null;
        foreach (var address in allowed)
        {
            try
            {
                return await options.Connect(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Test seam may fail with any exception; cancellation is excluded and must propagate.
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failure = exception;
            }
#pragma warning restore CA1031
        }

        Log(logger, DialFailedReason);
        throw new HttpRequestException("Outbound connection failed.", failure);
    }

    private static bool RequiresStricterPolicy(SocketsHttpConnectionContext context) =>
        context.InitialRequestMessage.Options.TryGetValue(
            new HttpRequestOptionsKey<bool>(OutboundHttpGuardOptions.StrictSubtitleRequestKey),
            out var strict) && strict;

    private static void Log(ILogger? logger, string reason) =>
        logger?.LogWarning("Outbound connection guard reason: {Reason}.", reason);

    internal sealed class OutboundSubtitleRequestMarkerHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Options.Set(new HttpRequestOptionsKey<bool>(OutboundHttpGuardOptions.StrictSubtitleRequestKey), true);
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class GuardDefaultsMarker
    {
    }
}
