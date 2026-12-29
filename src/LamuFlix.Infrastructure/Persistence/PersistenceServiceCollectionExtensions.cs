using System;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.Infrastructure.Enrichment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    private const string ConnectionStringName = "DefaultConnection";

    public static IServiceCollection AddLamuFlixPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' not configured. Set 'ConnectionStrings:{ConnectionStringName}' via user secrets " +
                "or the ConnectionStrings__DefaultConnection environment variable.");
        }

        services.AddDbContext<LamuFlixDbContext>(options => options.UseNpgsql(connectionString, o => o.UseVector()));
        services.AddHealthChecks().AddDbContextCheck<LamuFlixDbContext>("postgres", tags: [HealthCheckTags.Ready]);
        var profileSerializer = new CachedProfileSerializer();
        services.AddSingleton(profileSerializer);
        services.AddHybridCache()
            .AddSerializer(profileSerializer);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OutboxRelayWakeSignal>();
        services.TryAddSingleton<GenreWeightsCache>();
        services.TryAddSingleton<KeywordWeightsCache>();
        services.TryAddScoped<IMovieCatalog, EfMovieCatalog>();
        services.TryAddScoped<GenreWeightsCalculator>();
        services.TryAddScoped<KeywordWeightsCalculator>();
        services.AddOptions<TasteProfileCacheOptions>()
            .BindConfiguration(TasteProfileCacheOptions.SectionName)
            .Validate(
                options => options.Expiration > TimeSpan.Zero,
                $"{TasteProfileCacheOptions.SectionName}:{nameof(TasteProfileCacheOptions.Expiration)} must be greater than zero.")
            .Validate(
                options => double.IsFinite(options.WarningFraction)
                    && options.WarningFraction > 0.0
                    && options.WarningFraction <= 1.0,
                $"{TasteProfileCacheOptions.SectionName}:{nameof(TasteProfileCacheOptions.WarningFraction)} must be finite, greater than zero, and at most one.")
            .ValidateOnStart();
        services.AddOptions<HybridCacheOptions>()
            .Configure<IOptions<TasteProfileCacheOptions>>((hybrid, tasteProfile) =>
            {
                hybrid.DefaultEntryOptions = new HybridCacheEntryOptions
                {
                    Expiration = tasteProfile.Value.Expiration,
                    LocalCacheExpiration = tasteProfile.Value.Expiration,
                };
            });
        services.AddOptions<EnrichmentOptions>()
            .Validate(
                options => options.ClaimLease > TimeSpan.Zero,
                "Enrichment:ClaimLease must be explicitly configured and greater than zero when production persistence is registered")
            .ValidateOnStart();
        services.AddScoped<IMovieRepository, EfMovieRepository>();
        services.AddScoped<IEnrichmentOutbox, EfEnrichmentOutbox>();
        services.AddScoped<IPlaybackHistory, EfPlaybackHistory>();
        services.AddScoped<IRecommendationCandidateSource>(provider => new EfRecommendationCandidateSource(
            provider.GetRequiredService<LamuFlixDbContext>(),
            provider.GetService<ICandidateEvidenceStore>(),
            provider.GetService<IOptions<RecommendationOptions>>(),
            provider.GetService<TimeProvider>(),
            provider.GetService<IOutsideLibraryEvidenceResolver>(),
            provider.GetService<IOptions<OmdbQuotaOptions>>(),
            provider.GetService<EfOutsideLibraryChoiceStore>(),
            provider.GetService<IEnrichmentOutbox>(),
            provider.GetService<OutboxRelayWakeSignal>()));
        services.AddScoped<EfRecommendationProfileSource>();
        services.TryAddScoped<IRecommendationRowsVersionSource, EfRecommendationRowsVersionSource>();
        services.AddSingleton(provider => new HybridCachedRecommendationProfileSource(
            provider.GetRequiredService<HybridCache>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IOptions<TasteProfileCacheOptions>>(),
            profileSerializer,
            provider.GetRequiredService<ILogger<HybridCachedRecommendationProfileSource>>(),
            provider.GetRequiredService<IOptions<HybridCacheOptions>>()));
        services.AddSingleton<IRecommendationProfileSource>(
            provider => provider.GetRequiredService<HybridCachedRecommendationProfileSource>());
        services.AddScoped<IMovieFeaturesRepository, EfMovieFeaturesRepository>();
        services.AddScoped<IOmdbRequestGate, EfMetadataRequestGate>();
        services.TryAddScoped<ICandidateEvidenceStore, EfCandidateEvidenceStore>();
        services.TryAddScoped<ICandidateEvidenceWriter, CandidateEvidenceWriter>();
        services.TryAddSingleton<CandidateEvidenceFlightRegistry>();
        services.TryAddScoped<IOutsideLibraryEvidenceResolver, OutsideLibraryEvidenceResolver>();
        services.TryAddScoped<ISubtitleDownloadRecordStore, EfSubtitleDownloadStore>();
        services.TryAddScoped<EfOutsideLibraryChoiceStore>();
        services.AddScoped<MovieLibraryPathMigrationGate>();

        return services;
    }
}
