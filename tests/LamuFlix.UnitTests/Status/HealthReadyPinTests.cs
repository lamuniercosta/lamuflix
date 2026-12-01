using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Enrichment;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.RabbitMq;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LamuFlix.UnitTests.Status;

public sealed class HealthReadyPinTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadyGroup_PinsTheUnchangedHealthCheckNames(bool consumersOn)
    {
        // arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions { HostName = "broker", RetryDelay = TimeSpan.FromSeconds(30) }));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions()));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Database=unused;Username=unused;Password=unused",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = "X:/library",
                [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.ApiKey)}"] = "unused",
                [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}"] = "https://example.invalid/",
                [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.HostName)}"] = "broker",
            }).Build();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLamuFlixPersistence(configuration);
        services.AddLamuFlixOutboxRelay();
        if (consumersOn)
        {
            services.AddSingleton<IMetadataProvider, InactiveMetadataProvider>();
            services.AddSingleton<IMovieRepository, InactiveMovieRepository>();
            services.AddSingleton<IMovieFeaturesRepository, InactiveMovieFeaturesRepository>();
            services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(new FakeEmbeddingGenerator());
        }

        services.AddLamuFlixRabbitMq();

        // act
        using var provider = services.BuildServiceProvider();
        var ready = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Where(registration => registration.Tags.Contains(HealthCheckTags.Ready))
            .Select(registration => registration.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // assert
        var expected = consumersOn
            ? new[] { "enrichment-consumer", "features-consumer", "outbox-relay", "postgres", "rabbitmq" }
            : new[] { "outbox-relay", "postgres", "rabbitmq" };
        ready.ShouldBe(expected);
    }

    private sealed class InactiveMetadataProvider : IMetadataProvider
    {
        public Task<MetadataLookupResult> FindAsync(MetadataLookup lookup, CancellationToken ct) =>
            Task.FromResult<MetadataLookupResult>(new MetadataLookupResult.NotFound());
    }

    private sealed class InactiveMovieFeaturesRepository : IMovieFeaturesRepository
    {
        public Task<MovieFeaturesSnapshot?> GetByMovieIdAsync(
            MovieId movieId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<MovieFeaturesSnapshot?>(null);

        public Task UpsertAsync(MovieFeaturesSnapshot features, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<MovieId>> FindMovieIdsMissingFeaturesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MovieId>>([]);
    }

    private sealed class InactiveMovieRepository : IMovieRepository
    {
        public Task<Movie?> GetAsync(MovieId id, CancellationToken ct) => Task.FromResult<Movie?>(null);

        public Task AddAsync(Movie movie, CancellationToken ct) => Task.CompletedTask;

        public Task<bool> TryDeleteAsync(MovieId id, CancellationToken ct) => Task.FromResult(false);

        public Task<MovieId> NextIdentityAsync(CancellationToken ct) => Task.FromResult(new MovieId(1));

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<bool> TryClaimForEnrichmentAsync(MovieId id, CancellationToken ct) => Task.FromResult(false);

        public Task<IReadOnlyList<MovieId>> FindStrandedMovieIdsAsync(DateTimeOffset leaseCutoff, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MovieId>>([]);

        public Task<IReadOnlyList<MovieId>> SnapshotMovieIdsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MovieId>>([]);

        public Task<IReadOnlyList<LibraryPath>> SnapshotMoviePathsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LibraryPath>>([]);

        public Task<IReadOnlyList<Movie>> FindFailedMoviesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Movie>>([]);

        public Task<string?> GetPlotAsync(MovieId id, CancellationToken ct) => Task.FromResult<string?>(null);

        public Task<MovieId?> FindMovieIdByImdbIdAsync(ImdbId imdbId, CancellationToken ct) =>
            Task.FromResult<MovieId?>(null);
    }
}
