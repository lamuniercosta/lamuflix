using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class MovieCatalogRegistrationTests
{
    [Fact]
    public async Task BothExtensions_RepositoryAndCalculatorShareOneGenreWeightsCacheSingleton()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var configuration = Configuration();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(_ => configuration);
        services.AddLogging();
        services.AddSingleton<IEnrichmentStatusNotifier, RecordingEnrichmentStatusNotifier>();
        services.AddLamuFlixPersistence(configuration);
        services.AddSingleton(Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(1) }));
        services.AddMovieCatalog();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var cache = provider.GetRequiredService<GenreWeightsCache>();
        var calculator = scope.ServiceProvider.GetRequiredService<GenreWeightsCalculator>();
        var repository = scope.ServiceProvider.GetRequiredService<IMovieRepository>();
        var warm = GenreWeights.Calculate(new GenreCounts(1, new Dictionary<string, long> { ["7"] = 1 }));
        await cache.GetOrLoadAsync(_ => Task.FromResult(warm), ct);

        // act
        var viaCalculator = await calculator.GetAsync(ct);
        await repository.SaveChangesAsync(ct);
        var afterRepositorySave = await cache.GetOrLoadAsync(
            _ => Task.FromResult(GenreWeights.Calculate(new GenreCounts(2, new Dictionary<string, long> { ["7"] = 1 }))),
            ct);

        // assert
        services.Count(descriptor => descriptor.ServiceType == typeof(GenreWeightsCache)).ShouldBe(1);
        viaCalculator.ShouldBeSameAs(warm);
        afterRepositorySave.ShouldNotBeSameAs(warm);
    }

    private static IConfiguration Configuration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused",
                ["Enrichment:ClaimLease"] = "00:01:00",
            })
            .Build();
}
