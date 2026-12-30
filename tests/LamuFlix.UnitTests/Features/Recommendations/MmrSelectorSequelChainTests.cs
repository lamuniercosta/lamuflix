using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class MmrSelectorSequelChainTests
{
    private const double Lambda = 0.7;
    private const int Take = 10;

    private static readonly int[] SequelIds = [1, 2, 3, 4, 5, 6];
    private static readonly double[] SequelRelevances = [0.90, 0.89, 0.88, 0.87, 0.86, 0.85];
    private static readonly int[] OutsiderIds = [10, 11, 12, 13, 14];

    private static RecommendationOptions GenreOnlyOptions => new()
    {
        Weights = new SimilarityWeights
        {
            Collection = 0.0,
            Director = 0.0,
            Themes = 0.0,
            Plot = 0.0,
            Cast = 0.0,
            Genres = 1.0,
        },
    };

    private static KeywordCounts Counts => new(0, new Dictionary<string, long>());
    private static GenreWeights UniformGenreWeights => GenreWeights.Calculate(
        new GenreCounts(0, new Dictionary<string, long>()));

    [Fact]
    public void Select_LambdaPointSevenTakeTen_ProducesRatifiedDiversifiedOrder()
    {
        // arrange
        var pool = BuildFixture();
        int[] expected = [1, 10, 11, 12, 13, 14, 2, 3, 4, 5];

        // act
        var result = MmrSelector.Select(pool, Take, Lambda, GenreOnlyOptions, UniformGenreWeights, Counts)
            .Select(id => id.Value)
            .ToArray();

        // assert
        result.ShouldBe(expected);
    }

    [Fact]
    public void Select_SeedCapAcrossSequelChain_LeavesStandaloneOutsidersEligible()
    {
        var result = MmrSelector.Select(
                BuildFixture(),
                Take,
                Lambda,
                GenreOnlyOptions,
                UniformGenreWeights,
                Counts,
                maxPerBestSeed: 1)
            .Select(id => id.Value)
            .ToArray();

        result.Count(id => SequelIds.Contains(id)).ShouldBe(1);
        result.Count(OutsiderIds.Contains).ShouldBe(OutsiderIds.Length);
    }

    private static List<MmrCandidate> BuildFixture()
    {
        var pool = new List<MmrCandidate>(SequelIds.Length + OutsiderIds.Length);

        for (var index = 0; index < SequelIds.Length; index++)
        {
            pool.Add(new MmrCandidate(
                new MovieId(SequelIds[index]),
                SequelRelevances[index],
                new MovieFeatures(genres: ["Franchise"]),
                new MovieId(900)));
        }

        for (var index = 0; index < OutsiderIds.Length; index++)
        {
            pool.Add(new MmrCandidate(
                new MovieId(OutsiderIds[index]),
                0.80,
                new MovieFeatures(genres: [$"Outsider-{(char)('A' + index)}"])));
        }

        return pool;
    }

}
