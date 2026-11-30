using System;
using System.Collections.Generic;
using System.Net.Http;
using LamuFlix.Core.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace LamuFlix.IntegrationTests;

/// <summary>
/// Keeps an in-process API test host away from every real external API. Integration tests talk to
/// WireMock stubs on loopback only, never to OMDb, TMDb or OpenSubtitles themselves. The isolation
/// has three layers, so one forgotten override cannot leak a request:
/// the user-secrets configuration source is dropped (a developer's real keys never load),
/// each provider is pinned to a URL that cannot reach a real service,
/// and every <see cref="IHttpClientFactory"/> client refuses any request whose host is not loopback.
/// </summary>
internal static class TestHostNetworkIsolation
{
    public const string BlockedRequestMessagePrefix = TestEgressGuardHandler.BlockedRequestMessagePrefix;

    private const string UserSecretsFileName = "secrets.json";
    private const string UnreachableBaseUrl = "https://example.invalid/";

    /// <summary>
    /// Provider settings every test host starts from. They override the real URLs in appsettings.json
    /// and match what a CI runner without user secrets sees. A test that needs a provider overrides
    /// these with a WireMock URL in its own settings.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string?>> SafeProviderSettings { get; } =
    [
        new($"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}", UnreachableBaseUrl),
        new($"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}", "false"),
        new($"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}", UnreachableBaseUrl),
        new($"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}", string.Empty),
        new($"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.BaseUrl)}", string.Empty),
        new($"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.ApiKey)}", string.Empty),
    ];

    public static void Apply(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureAppConfiguration(static (_, configuration) => RemoveUserSecrets(configuration));
        builder.ConfigureTestServices(BlockNonLoopbackHttp);
    }

    public static bool IsUserSecretsSource(IConfigurationSource source) =>
        source is JsonConfigurationSource { Path: { } path }
        && path.EndsWith(UserSecretsFileName, StringComparison.OrdinalIgnoreCase);

    private static void RemoveUserSecrets(IConfigurationBuilder configuration)
    {
        for (var index = configuration.Sources.Count - 1; index >= 0; index--)
        {
            if (IsUserSecretsSource(configuration.Sources[index]))
            {
                configuration.Sources.RemoveAt(index);
            }
        }
    }

    private static void BlockNonLoopbackHttp(IServiceCollection services) =>
        services.AddSingleton<IHttpMessageHandlerBuilderFilter, TestEgressGuardFilter>();

    private sealed class TestEgressGuardFilter : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) =>
            builder =>
            {
                next(builder);
                var followRedirects = GuardedHttpClientFactory.DisableAutoRedirect(builder.PrimaryHandler);
                builder.AdditionalHandlers.Insert(0, new TestEgressGuardHandler(followRedirects: followRedirects));
            };
    }
}
