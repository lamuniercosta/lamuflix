using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class OutboundHttpClientGuardRegistrationTests
{
    private const string UnguardedClientName = "UnguardedControlClient";
    private const string OmdbName = "OmdbMetadataProvider";
    private const string TmdbName = "TmdbMetadataProvider";
    private const string SubtitleName = "ISubtitleProvider";
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(3);

    [Fact]
    public void ApiComposition_DiscoveredFactoryClients_AllCarryTheSharedGuard()
    {
        // arrange
        using var host = new ApiHostFactory();
        var factory = host.Services.GetRequiredService<IHttpClientFactory>();
        var names = DiscoverClientNames(host.Services);
        names.ShouldNotBeEmpty();

        // act
        var inspected = names
            .Select(name => new { Name = name, Handler = PrimaryHandler(factory, name) })
            .ToArray();

        // assert
        foreach (var entry in inspected)
        {
            var sockets = entry.Handler.ShouldBeOfType<SocketsHttpHandler>();
            sockets.ConnectCallback.ShouldNotBeNull();
            sockets.UseProxy.ShouldBeFalse();
        }
        inspected.ShouldContain(entry => entry.Name == OmdbName);
        inspected.ShouldContain(entry => entry.Name == TmdbName);
        inspected.ShouldContain(entry => entry.Name == SubtitleName);
        inspected.ShouldContain(entry => entry.Name.Contains("IEmbeddingGenerator", StringComparison.Ordinal));
        inspected.Single(entry => entry.Name == SubtitleName).Handler.ShouldBeOfType<SocketsHttpHandler>()
            .AllowAutoRedirect.ShouldBeFalse();
    }

    [Fact]
    public void AddedUnguardedRegistration_IndependentDiscovery_FindsItAndFailsTheGuardCheck()
    {
        // arrange
        var services = BuildComposition();
        services.AddHttpClient(UnguardedClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new HttpClientHandler());
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();
        var names = DiscoverClientNames(provider);

        // act
        var unguarded = names.Single(name => name == UnguardedClientName);
        var handler = PrimaryHandler(factory, unguarded);

        // assert
        names.ShouldContain(OmdbName);
        names.ShouldContain(TmdbName);
        names.ShouldContain(SubtitleName);
        IsGuarded(handler).ShouldBeFalse();
        names.Count(name => name == UnguardedClientName).ShouldBe(1);
    }

    [Fact]
    public void UnguardedPrimaryHandler_NegativeControl_FailsTheSameInspection()
    {
        // arrange
        using var client = new HttpClient(new HttpClientHandler());
        var handler = PrimaryHandler(client);

        // act
        var guarded = IsGuarded(handler);

        // assert
        guarded.ShouldBeFalse();
        handler.ShouldBeOfType<HttpClientHandler>();
    }

    [Fact]
    public void RepeatedInstallationThroughThreeInstallPoints_AppliesDefaultsOnce()
    {
        // arrange
        var services = new ServiceCollection();
        services.AddLogging();
        ConfigureProviderOptions(services);

        // act
        services.AddMetadataProvider();
        var afterFirst = GuardMarkerCount(services);
        services.AddOllamaEmbeddingGenerator();
        services.AddSubtitleProvider();
        services.AddMetadataProvider();
        services.AddOllamaEmbeddingGenerator();
        services.AddSubtitleProvider();
        var afterRepeats = GuardMarkerCount(services);

        // assert
        afterFirst.ShouldBe(1);
        afterRepeats.ShouldBe(1);
    }

    [Fact]
    public void RepeatedInstallationThroughThreeInstallPoints_KeepsTheSubtitleCallbackAndRedirectSetting()
    {
        // arrange
        var services = new ServiceCollection();
        services.AddLogging();
        ConfigureProviderOptions(services);
        for (var index = 0; index < 3; index++)
        {
            services.AddMetadataProvider();
            services.AddOllamaEmbeddingGenerator();
            services.AddSubtitleProvider();
        }

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // act
        var handler = PrimaryHandler(factory, SubtitleName);

        // assert
        var sockets = handler.ShouldBeOfType<SocketsHttpHandler>();
        sockets.ConnectCallback.ShouldNotBeNull();
        sockets.AllowAutoRedirect.ShouldBeFalse();
        sockets.UseProxy.ShouldBeFalse();
    }

    [Fact]
    public void GuardInstallation_KeepsQuotaResilienceAndClientTimeouts()
    {
        // arrange
        var services = BuildComposition();
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // act
        var quota = services.Where(descriptor => descriptor.ServiceType == typeof(MetadataQuotaHandler)).ToArray();
        var metadataResilience = provider.GetRequiredService<IOptions<MetadataProviderResilienceOptions>>().Value;
        var ollamaResilience = provider.GetRequiredService<IOptions<OllamaResilienceOptions>>().Value;
        var configuredPipelines = services.Count(descriptor =>
            descriptor.ServiceType == typeof(IConfigureOptions<HttpStandardResilienceOptions>));
        var ollamaName = DiscoverClientNames(provider)
            .Single(name => name.Contains("IEmbeddingGenerator", StringComparison.Ordinal));
        var timeouts = new[]
        {
            factory.CreateClient(OmdbName).Timeout,
            factory.CreateClient(TmdbName).Timeout,
            factory.CreateClient(SubtitleName).Timeout,
            factory.CreateClient(ollamaName).Timeout,
        };

        // assert
        quota.Length.ShouldBe(1);
        quota[0].Lifetime.ShouldBe(ServiceLifetime.Transient);
        metadataResilience.MaxRetryAttempts.ShouldBe(3);
        metadataResilience.AttemptTimeout.ShouldBe(AttemptTimeout);
        metadataResilience.TotalTimeout.ShouldBe(TotalTimeout);
        ollamaResilience.MaxRetryAttempts.ShouldBe(3);
        ollamaResilience.AttemptTimeout.ShouldBe(AttemptTimeout);
        ollamaResilience.TotalTimeout.ShouldBe(TotalTimeout);
        configuredPipelines.ShouldBeGreaterThanOrEqualTo(2);
        timeouts.ShouldAllBe(timeout => timeout == System.Threading.Timeout.InfiniteTimeSpan);
    }

    [Fact]
    public void SubtitleGuard_WithoutAllowPrivateAddressesSetting_KeepsPrivateDenialsEnforced()
    {
        // arrange
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal);

        // act
        var guard = ResolveGuardOptions(settings);

        // assert
        guard.RelaxSubtitlePrivateAddressDenials.ShouldBeFalse();
    }

    [Fact]
    public void SubtitleGuard_WithAllowPrivateAddressesTrue_RelaxesSubtitlePrivateAddressDenials()
    {
        // arrange
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.AllowPrivateAddresses)}"] = "true",
        };

        // act
        var guard = ResolveGuardOptions(settings);

        // assert
        guard.RelaxSubtitlePrivateAddressDenials.ShouldBeTrue();
    }

    private static OutboundHttpGuardOptions ResolveGuardOptions(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSubtitleProvider();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<OutboundHttpGuardOptions>();
    }

    private static ServiceCollection BuildComposition()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        ConfigureProviderOptions(services);
        services.AddMetadataProvider();
        services.AddOllamaEmbeddingGenerator();
        services.AddSubtitleProvider();
        return services;
    }

    private static void ConfigureProviderOptions(IServiceCollection services)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = "C:/library",
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.ApiKey)}"] = "sentinel",
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}"] = "https://omdb.invalid/",
            [$"{OmdbQuotaOptions.SectionName}:{nameof(OmdbQuotaOptions.DailyLimit)}"] = "1000",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = "true",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = "sentinel",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "https://tmdb.invalid/3/",
            [$"{OllamaOptions.SectionName}:{nameof(OllamaOptions.Endpoint)}"] = "http://ollama.invalid/",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.MaxRetryAttempts)}"] = "3",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.BaseDelay)}"] = "00:00:00",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.AttemptTimeout)}"] = "00:00:01",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.TotalTimeout)}"] = "00:00:03",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.SamplingDuration)}"] = "00:00:03",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.MaxRetryAttempts)}"] = "3",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.BaseDelay)}"] = "00:00:00",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.AttemptTimeout)}"] = "00:00:01",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.TotalTimeout)}"] = "00:00:03",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.SamplingDuration)}"] = "00:00:03",
            [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.HostName)}"] = "localhost",
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.ClaimLease)}"] = "00:05:00",
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.SweepInterval)}"] = "00:01:00",
            [$"{FeatureOptions.SectionName}:{nameof(FeatureOptions.LocalPlay)}"] = "false",
        };
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddLamuFlixOptions();
    }

    private static string[] DiscoverClientNames(IServiceProvider provider) =>
        [.. provider.GetServices<IConfigureOptions<HttpClientFactoryOptions>>()
            .Select(configuration => configuration.GetType().GetProperty("Name")?.GetValue(configuration) as string)
            .OfType<string>()
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)];

    private static int GuardMarkerCount(IServiceCollection services) =>
        services.Count(descriptor => descriptor.ServiceType.Name.Contains("GuardDefaultsMarker", StringComparison.Ordinal));

    private static HttpMessageHandler PrimaryHandler(IHttpClientFactory factory, string name)
    {
        using var client = factory.CreateClient(name);
        return PrimaryHandler(client);
    }

    private static HttpMessageHandler PrimaryHandler(HttpClient client)
    {
        var handler = FindHandlerField(client.GetType())
            ?.GetValue(client) as HttpMessageHandler
            ?? throw new InvalidOperationException("HttpClient handler field not found.");
        while (handler is DelegatingHandler delegating && delegating.InnerHandler is not null)
        {
            handler = delegating.InnerHandler;
        }

        return handler;
    }

    private static FieldInfo? FindHandlerField(Type? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            var field = current
                .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .FirstOrDefault(candidate => typeof(HttpMessageHandler).IsAssignableFrom(candidate.FieldType));
            if (field is not null)
            {
                return field;
            }
        }

        return null;
    }

    private static bool IsGuarded(HttpMessageHandler handler) =>
        handler is SocketsHttpHandler sockets && sockets.ConnectCallback is not null && !sockets.UseProxy;
}
