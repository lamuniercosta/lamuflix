using System;
using System.Reflection;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class RecommendationWeightsCacheSharingTests(ApiHostFactory factory)
    : IClassFixture<ApiHostFactory>
{
    [Fact]
    public void RealApiContainer_RepositoryCalculatorsAndDecorator_ShareSingletonWeightCaches()
    {
        // arrange
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var genreCache = factory.Services.GetRequiredService<GenreWeightsCache>();
        var keywordCache = factory.Services.GetRequiredService<KeywordWeightsCache>();
        var repository = scope.ServiceProvider.GetRequiredService<IMovieRepository>();
        var genreCalculator = scope.ServiceProvider.GetRequiredService<GenreWeightsCalculator>();
        var keywordCalculator = scope.ServiceProvider.GetRequiredService<KeywordWeightsCalculator>();
        var decorator = scope.ServiceProvider.GetRequiredService<CachingGetRecommendationRowsQueryHandler>();

        // assert
        FieldOfType<GenreWeightsCache>(repository).ShouldBeSameAs(genreCache);
        FieldOfType<KeywordWeightsCache>(repository).ShouldBeSameAs(keywordCache);
        FieldOfType<GenreWeightsCache>(genreCalculator).ShouldBeSameAs(genreCache);
        FieldOfType<KeywordWeightsCache>(keywordCalculator).ShouldBeSameAs(keywordCache);
        FieldOfType<GenreWeightsCache>(decorator).ShouldBeSameAs(genreCache);
        FieldOfType<KeywordWeightsCache>(decorator).ShouldBeSameAs(keywordCache);
        factory.Services.GetRequiredService<GenreWeightsCache>().ShouldBeSameAs(genreCache);
    }

    private static object? FieldOfType<T>(object instance)
    {
        for (var type = instance.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (field.FieldType == typeof(T))
                {
                    return field.GetValue(instance);
                }
            }
        }

        throw new InvalidOperationException($"No field of type {typeof(T).Name} on {instance.GetType().Name}.");
    }
}
