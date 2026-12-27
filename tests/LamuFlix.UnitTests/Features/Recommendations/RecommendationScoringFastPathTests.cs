using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationScoringFastPathTests
{
    private static readonly string[] GenreTokens = ["Drama", "drama", "DRAMA", " Drama ", "Comedy", "Noir", " "];
    private static readonly string[] PersonTokens = ["Ana", "ana ", "ANA", "Lee", "Wong", "Campion", " "];
    private static readonly string[] KeywordTokens = ["alpha", "ALPHA", " alpha ", "beta", "gamma", "delta", " "];
    private static readonly string[] CollectionNames = ["Saga", "Saga ", "Trilogy", "", " "];
    private static readonly float[][] Embeddings =
    [
        [],
        [1f, 0f],
        [0f, 1f],
        [0.6f, 0.8f],
        [1f, 0f, 0f],
        [float.NaN, 0f],
        [0f, 0f],
        [-1f, 0f],
        [float.PositiveInfinity, 0f],
    ];
    private static readonly double[] Lambdas = [0.0, 0.5, 1.0];
    private static readonly int[] Takes = [0, 1, 3, 8, 20];
    private static readonly double[] Relevances = [0.0, 0.25, 0.5, 0.5, 0.75, 1.0];
    private static readonly int?[] Collections = [null, 1, 2];
    private static readonly MovieId?[] BestSeeds = [null, new MovieId(101), new MovieId(102)];
    private static readonly int[] SeedCaps = [int.MaxValue, 1, 2];
    private static readonly int[] CollectionCaps = [int.MaxValue, 1, 2];
    private static readonly int LibrarySize = 8;

    private static GenreWeights Genres => GenreWeights.Calculate(
        new GenreCounts(100, new Dictionary<string, long>
        {
            ["Drama"] = 40,
            ["Comedy"] = 30,
            ["Noir"] = 5,
            ["Action"] = 20,
        }));

    private static KeywordCounts Counts => new(
        100,
        new Dictionary<string, long>
        {
            ["alpha"] = 10,
            ["ALPHA"] = 12,
            ["beta"] = 20,
            ["gamma"] = 40,
            ["delta"] = 2,
        });

    [Property(MaxTest = 120)]
    [Trait("Category", "Property")]
    public void ScoreSeed_GeneratedNames_MatchesReference(int seed, int takeSeed, int variantSeed) =>
        AssertGeneratedScoreSeedMatchesReference(seed, takeSeed, variantSeed, NamesOnlyFeatures);

    [Property(MaxTest = 120)]
    [Trait("Category", "Property")]
    public void ScoreSeed_GeneratedCollectionsAndEmbeddings_MatchesReference(int seed, int takeSeed, int variantSeed) =>
        AssertGeneratedScoreSeedMatchesReference(seed, takeSeed, variantSeed, CollectionsAndEmbeddingsFeatures);

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void MmrSelector_GeneratedPool_MatchesReference(int seed, int takeSeed, int lambdaSeed, int capSeed)
    {
        // arrange
        var options = OptionsForVariant(seed);
        var take = Takes[Index(takeSeed, Takes.Length)];
        var lambda = Lambdas[Index(lambdaSeed, Lambdas.Length)];
        var maxSeed = SeedCaps[Index(capSeed, SeedCaps.Length)];
        var maxCollection = CollectionCaps[Index(capSeed / 3, CollectionCaps.Length)];
        var pool = BuildPool(seed);
        var context = ContextFor(CrowdScoring.Disabled);

        // act
        var actual = MmrSelector.SelectWithState(pool, take, lambda, options, Genres, Counts, maxSeed, maxCollection, context);
        var publicResult = MmrSelector.Select(pool, take, lambda, options, Genres, Counts, maxSeed, maxCollection);
        var expected = ReferenceMmr(pool, take, lambda, options, Genres, Counts, maxSeed, maxCollection);

        // assert
        Ids(actual).ShouldBe(Ids(expected));
        Ids(publicResult).ShouldBe(Ids(expected));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public void SeedCollectionGrouper_GeneratedPool_MatchesReference(int seed, int takeSeed)
    {
        // arrange
        var options = OptionsForVariant(seed);
        var take = Takes[Index(takeSeed, Takes.Length)];
        var pool = BuildPool(seed);
        var seedFeatures = BuildFeatures(seed, 0);
        var order = pool.Select(candidate => candidate.MovieId).Reverse().ToImmutableList();

        // act
        var actual = SeedCollectionGrouper.Group(pool, order, seedFeatures, take, options, Genres, Counts);
        var expected = ReferenceGroup(pool, order, seedFeatures, take, options, Genres, Counts);

        // assert
        Ids(actual).ShouldBe(Ids(expected));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(50)]
    public void ScoreSeed_TakeZeroOneOrMoreThanLibrary_MatchesReference(int take)
    {
        // arrange
        var options = new RecommendationOptions();
        var entries = BuildLibrary(7);
        var (scorer, context) = ScorerFor(options, new TmdbOptions(), CrowdLinks.Empty);

        // act
        var actual = scorer.ScoreSeed(entries[0].Features, entries, entries[0].Id, take, context, CancellationToken.None);
        var expected = ReferenceScoreSeed(entries[0].Features, entries, entries[0].Id, take, options, context);

        // assert
        AssertMoviesMatch(actual, expected);
    }

    [Fact]
    public void ScoreSeed_EmbeddingEdgeCases_MatchesReference()
    {
        // arrange
        var options = new RecommendationOptions { MinimumSimilarity = 0.0 };
        var entries = EmbeddingEntries();
        var (scorer, context) = ScorerFor(options, new TmdbOptions(), CrowdLinks.Empty);

        // act
        var actual = scorer.ScoreSeed(entries[0].Features, entries, entries[0].Id, 20, context, CancellationToken.None);
        var expected = ReferenceScoreSeed(entries[0].Features, entries, entries[0].Id, 20, options, context);

        // assert
        AssertMoviesMatch(actual, expected);
    }

    [Fact]
    public void ScoreSeed_CaseAndWhitespaceNames_MatchesReference()
    {
        // arrange
        var options = new RecommendationOptions { MinimumSimilarity = 0.0 };
        var entries = BuildLibrary(11);
        var (scorer, context) = ScorerFor(options, new TmdbOptions(), CrowdLinks.Empty);

        // act
        var actual = scorer.ScoreSeed(entries[1].Features, entries, entries[1].Id, 20, context, CancellationToken.None);
        var expected = ReferenceScoreSeed(entries[1].Features, entries, entries[1].Id, 20, options, context);

        // assert
        AssertMoviesMatch(actual, expected);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(true, 0.05)]
    public void ScoreSeed_CrowdActiveAndInactive_MatchesReference(bool active, double? threshold)
    {
        // arrange
        var options = new RecommendationOptions
        {
            CrowdEnabled = active,
            CrowdActiveStrongMatchThreshold = threshold,
            MinimumSimilarity = 0.05,
        };
        var tmdb = active ? new TmdbOptions { Enabled = true, ApiKey = "test-key" } : new TmdbOptions();
        var entries = BuildLibrary(3);
        var links = CrowdLinks.Create([(entries[0].Id, entries[1].Id), (entries[2].Id, entries[3].Id)]);
        var (scorer, context) = ScorerFor(options, tmdb, links);

        // act
        var actual = scorer.ScoreSeed(entries[0].Features, entries, entries[0].Id, 20, context, CancellationToken.None);
        var expected = ReferenceScoreSeed(entries[0].Features, entries, entries[0].Id, 20, options, context);

        // assert
        AssertMoviesMatch(actual, expected);
    }

    [Fact]
    public void PreparedAdmission_WithCrowdCriterion_MatchesBreakdownClassification()
    {
        // arrange
        var options = new RecommendationOptions { CrowdEnabled = true, MinimumSimilarity = 0.9 };
        var tmdb = new TmdbOptions { Enabled = true, ApiKey = "test-key" };
        var links = CrowdLinks.Create([(new MovieId(1), new MovieId(2))]);
        var crowd = CrowdScoring.Resolve(options, tmdb, links);
        var context = new ScoringContext(options, Genres, PrepareWeights(options), crowd);
        var seed = new PreparedMovie(new MovieFeatures(genres: ["Drama"]), context, new MovieId(1));
        var linked = new PreparedMovie(new MovieFeatures(genres: ["Comedy"]), context, new MovieId(2));
        var unlinked = new PreparedMovie(new MovieFeatures(genres: ["Comedy"]), context, new MovieId(3));
        var criteria = new HashSet<string>(["Crowd"], StringComparer.OrdinalIgnoreCase);

        // act
        var linkedFast = SimilarityScorer.IsStrongPrepared(SimilarityScorer.ScorePreparedValues(seed, linked, context), context, criteria);
        var linkedReference = ReferenceClassify(SimilarityScorer.ScorePreparedFull(seed, linked, context), options, true, criteria) == 2;
        var unlinkedFast = SimilarityScorer.IsStrongPrepared(SimilarityScorer.ScorePreparedValues(seed, unlinked, context), context, criteria);

        // assert
        linkedFast.ShouldBe(linkedReference);
        linkedFast.ShouldBeTrue();
        unlinkedFast.ShouldBeFalse();
    }

    [Fact]
    public void ScoreSeed_CrowdCriterionInOptions_StillThrowsInvalidOptions()
    {
        // arrange
        var options = new RecommendationOptions { StrongReasonCriteria = ["Crowd"] };
        var entries = BuildLibrary(1);
        var (scorer, context) = ScorerFor(options, new TmdbOptions(), CrowdLinks.Empty);

        // act
        var failure = Should.Throw<ArgumentOutOfRangeException>(() =>
            scorer.ScoreSeed(entries[0].Features, entries, entries[0].Id, 10, context, CancellationToken.None));

        // assert
        failure.ParamName.ShouldBe("options");
    }

    [Fact]
    public void MmrSelector_TiesAndCaps_MatchesReference()
    {
        // arrange
        var options = new RecommendationOptions();
        var features = new MovieFeatures(genres: ["Drama"], directors: ["Ana"]);
        var pool = new List<MmrCandidate>
        {
            new(new MovieId(5), 0.5, features, new MovieId(90)),
            new(new MovieId(2), 0.5, features, new MovieId(90)),
            new(new MovieId(3), 0.5, features, new MovieId(91)),
            new(new MovieId(1), 0.5, new MovieFeatures(genres: ["Drama"], directors: ["Ana"]), new MovieId(91)),
        };
        var context = ContextFor(CrowdScoring.Disabled);

        // act
        var actual = MmrSelector.SelectWithState(pool, 4, 0.5, options, Genres, Counts, 1, 1, context);
        var expected = ReferenceMmr(pool, 4, 0.5, options, Genres, Counts, 1, 1);

        // assert
        Ids(actual).ShouldBe(Ids(expected));
    }

    [Fact]
    public void MmrSelector_RealisticPool_IsLazy()
    {
        // arrange
        const int candidateCount = 200;
        const int take = 10;
        var options = new RecommendationOptions();
        var pool = Enumerable.Range(1, candidateCount)
            .Select(id => new MmrCandidate(new MovieId(id), Relevance(id), BuildFeatures(id, id)))
            .ToList();
        var context = ContextFor(CrowdScoring.Disabled);

        // act
        var actual = MmrSelector.SelectWithState(pool, take, 0.7, options, Genres, Counts, int.MaxValue, int.MaxValue, context);
        var expected = ReferenceMmr(pool, take, 0.7, options, Genres, Counts, int.MaxValue, int.MaxValue);

        // assert
        Ids(actual).ShouldBe(Ids(expected));
        context.PairScoreCount.ShouldBeLessThan(candidateCount * take / 2);
    }

    private static void AssertMoviesMatch(
        ImmutableList<RecommendedMovie> actual,
        ImmutableList<RecommendedMovie> expected)
    {
        actual.Select(movie => movie.Summary.Id.Value).ShouldBe(expected.Select(movie => movie.Summary.Id.Value));
        actual.Select(movie => BitConverter.DoubleToInt64Bits(movie.Score))
            .ShouldBe(expected.Select(movie => BitConverter.DoubleToInt64Bits(movie.Score)));
        actual.Select(EvidenceText).ShouldBe(expected.Select(EvidenceText));
    }

    private static string EvidenceText(RecommendedMovie movie) =>
        string.Join("||", movie.Evidence.Select(entry =>
            $"{entry.Criterion}:{entry.Text}:{string.Join(",", entry.MatchedNames)}"));

    private static IEnumerable<int> Ids(IEnumerable<MovieId> ids) => ids.Select(id => id.Value);

    private static double Relevance(int value) => Relevances[Index(value, Relevances.Length)];

    private static double WatchedValue(RecommendationLibraryEntry entry) => entry.IsWatched ? 1.0 : 0.0;

    private static int Index(int value, int length) => (value & int.MaxValue) % length;

    private static string Pick(string[] tokens, int value) => tokens[Index(value, tokens.Length)];

    private static List<RecommendationLibraryEntry> BuildLibrary(int seed) =>
        [.. Enumerable.Range(0, LibrarySize).Select(index => BuildEntry(seed, index))];

    private static void AssertGeneratedScoreSeedMatchesReference(
        int seed,
        int takeSeed,
        int variantSeed,
        Func<MovieFeatures, MovieFeatures> transform)
    {
        // arrange
        var options = OptionsForVariant(variantSeed);
        var take = Takes[Index(takeSeed, Takes.Length)];
        var entries = BuildLibrary(seed)
            .Select(entry => new RecommendationLibraryEntry(transform(entry.Features), entry.Summary))
            .ToList();
        var (scorer, context) = ScorerFor(options, new TmdbOptions(), CrowdLinks.Empty);

        // act
        var actual = scorer.ScoreSeed(entries[0].Features, entries, entries[0].Id, take, context, CancellationToken.None);
        var expected = ReferenceScoreSeed(entries[0].Features, entries, entries[0].Id, take, options, context);

        // assert
        AssertMoviesMatch(actual, expected);
    }

    private static MovieFeatures NamesOnlyFeatures(MovieFeatures features) =>
        new(
            genres: features.Genres,
            directors: features.Directors,
            cast: features.Cast,
            keywordNames: features.KeywordNames);

    private static MovieFeatures CollectionsAndEmbeddingsFeatures(MovieFeatures features) =>
        new(
            collectionId: features.CollectionId,
            collectionName: features.CollectionName,
            plotEmbedding: features.PlotEmbedding);

    private static List<RecommendationLibraryEntry> EmbeddingEntries() =>
        [.. Embeddings.Select((embedding, index) => EmbeddingEntry(index + 1, embedding))];

    private static RecommendationLibraryEntry EmbeddingEntry(int id, float[] embedding) =>
        new(
            new MovieFeatures(genres: ["Drama"], keywordNames: ["alpha"], plotEmbedding: embedding),
            SummaryFor(id, false, Review.None));

    private static RecommendationLibraryEntry BuildEntry(int seed, int index)
    {
        var id = index + 1;
        return new RecommendationLibraryEntry(
            BuildFeatures(seed, index),
            SummaryFor(id, (index & 1) == 0, ReviewFor(index)));
    }

    private static MovieSummary SummaryFor(int id, bool watched, Review review) =>
        new(
            new MovieId(id),
            $"Movie {id}",
            null,
            2000,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            watched,
            review);

    private static Review ReviewFor(int index) => (index % 5) switch
    {
        3 => Review.Disliked,
        4 => Review.Liked,
        _ => Review.None,
    };

    private static MovieFeatures BuildFeatures(int seed, int index)
    {
        var value = seed * 31 + index * 17;
        return new MovieFeatures(
            genres: BuildNames(GenreTokens, value, 2),
            directors: BuildNames(PersonTokens, value + 3, 2),
            cast: BuildNames(PersonTokens, value + 5, 3),
            keywordNames: BuildNames(KeywordTokens, value + 7, 2),
            collectionId: CollectionFor(value),
            collectionName: Pick(CollectionNames, value + 9),
            plotEmbedding: Embeddings[Index(value + 11, Embeddings.Length)]);
    }

    private static string[] BuildNames(string[] tokens, int value, int count) =>
        [.. Enumerable.Range(0, Index(value, count) + 1).Select(offset => Pick(tokens, value + offset * 2))];

    private static int? CollectionFor(int value) => Collections[Index(value + 13, Collections.Length)];

    private static List<MmrCandidate> BuildPool(int seed) =>
        [.. Enumerable.Range(0, 10).Select(index => BuildCandidate(seed, index))];

    private static MmrCandidate BuildCandidate(int seed, int index)
    {
        var value = seed * 37 + index * 13;
        return new MmrCandidate(
            new MovieId(index + 1),
            Relevance(value),
            BuildFeatures(seed, index),
            BestSeeds[Index(value + 17, BestSeeds.Length)]);
    }

    private static RecommendationOptions OptionsForVariant(int seed)
    {
        var variant = Index(seed, 4);
        var lambda = Lambdas[Index(seed, Lambdas.Length)];
        return variant switch
        {
            0 => new RecommendationOptions { MmrLambda = lambda },
            1 => new RecommendationOptions { MmrLambda = lambda, MinimumSimilarity = 0.0 },
            2 => new RecommendationOptions { MmrLambda = lambda, StrongReasonCriteria = [] },
            _ => new RecommendationOptions
            {
                MmrLambda = lambda,
                MinimumSimilarity = 0.05,
                StrongReasonCriteria = ["Collection", "Director", "Themes"],
            },
        };
    }

    private static IReadOnlyDictionary<string, double> PrepareWeights(RecommendationOptions options) =>
        SimilarityScorer.PrepareKeywordWeights(options, Counts);

    private static PerSeedScoringContext ContextFor(CrowdScoring crowdScoring) =>
        new(Genres, Counts, EmptyProfile(), crowdScoring);

    private static RecommendationProfileInputs EmptyProfile() =>
        new([], ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty);

    private static (PerSeedRecommendationScorer Scorer, PerSeedScoringContext Context) ScorerFor(
        RecommendationOptions options,
        TmdbOptions tmdb,
        CrowdLinks links)
    {
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long>
            {
                ["Drama"] = 40,
                ["Comedy"] = 30,
                ["Noir"] = 5,
                ["Action"] = 20,
            })));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Counts));
        var profile = Substitute.For<IRecommendationProfileSource>();
        profile.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(EmptyProfile()));
        var scorer = new PerSeedRecommendationScorer(
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            profile,
            Microsoft.Extensions.Options.Options.Create(options),
            Microsoft.Extensions.Options.Options.Create(tmdb));
        var context = scorer.LoadContextAsync(false, new MovieId(1), links, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        return (scorer, context);
    }

    private static ImmutableList<RecommendedMovie> ReferenceScoreSeed(
        MovieFeatures selectedFeatures,
        IReadOnlyList<RecommendationLibraryEntry> entries,
        MovieId selectedMovieId,
        int take,
        RecommendationOptions options,
        PerSeedScoringContext context)
    {
        var criteria = new HashSet<string>(options.StrongReasonCriteria ?? [], StringComparer.OrdinalIgnoreCase);
        var keywordWeights = SimilarityScorer.PrepareKeywordWeights(options, context.KeywordCounts);
        var scored = new List<RefScored>();
        foreach (var entry in entries)
        {
            ReferenceScoreEntry(selectedFeatures, selectedMovieId, entry, options, context, criteria, keywordWeights, scored);
        }

        var offset = BlendScorer.NonNegativeOffset(scored.Select(item => item.Score));
        var aboveBar = scored.Where(item => item.Tier == 1).ToList();
        var strongReason = scored.Where(item => item.Tier == 2).ToList();
        var ids = ReferenceSelectTier(aboveBar, take, selectedFeatures, options, context, offset);
        var strongIds = ReferenceSelectTier(strongReason, Math.Max(0, take - ids.Count), selectedFeatures, options, context, offset);
        var byId = scored.ToDictionary(item => item.Library.Id);
        return [.. ids.Concat(strongIds).Select(id => byId[id]).Select(item => ReferenceMovie(item, options))];
    }

    private static void ReferenceScoreEntry(
        MovieFeatures selectedFeatures,
        MovieId selectedMovieId,
        RecommendationLibraryEntry entry,
        RecommendationOptions options,
        PerSeedScoringContext context,
        HashSet<string> criteria,
        IReadOnlyDictionary<string, double> keywordWeights,
        List<RefScored> scored)
    {
        if (entry.Id == selectedMovieId || entry.Review.IsDisliked)
        {
            return;
        }

        var similarity = SimilarityScorer.Score(
            selectedFeatures,
            entry.Features,
            options,
            context.GenreWeights,
            keywordWeights,
            context.CrowdScoring,
            selectedMovieId,
            entry.Id);
        var tier = ReferenceClassify(similarity, options, context.CrowdScoring.Active, criteria);
        if (tier == 0)
        {
            return;
        }

        var blended = BlendScorer.Score(similarity.Score, WatchedValue(entry), options);
        scored.Add(new RefScored(entry, entry.Features, blended, similarity.Breakdown, similarity.Reasons, tier));
    }

    private static RecommendedMovie ReferenceMovie(RefScored item, RecommendationOptions options) =>
        new(
            item.Library.Summary,
            item.Score,
            SimilarityScorer.BuildEvidence(
                new SimilarityResult(item.Score, item.Reasons) { Breakdown = item.Breakdown },
                options));

    private static int ReferenceClassify(
        SimilarityResult similarity,
        RecommendationOptions options,
        bool crowdActive,
        HashSet<string> criteria)
    {
        if (similarity.Score >= SimilarityScorer.StrongMatchThreshold(options, crowdActive))
        {
            return 1;
        }

        return ReferenceHasStrong(similarity.Breakdown, criteria) ? 2 : 0;
    }

    private static bool ReferenceHasStrong(ImmutableList<CriterionContribution> breakdown, HashSet<string> criteria)
    {
        foreach (var contribution in breakdown)
        {
            if (IsStrongContribution(contribution, criteria))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsStrongContribution(CriterionContribution contribution, HashSet<string> criteria) =>
        contribution.Weight > 0.0 && contribution.Value >= 1.0 && criteria.Contains(contribution.Name);

    private static ImmutableList<MovieId> ReferenceSelectTier(
        List<RefScored> tier,
        int budget,
        MovieFeatures selectedFeatures,
        RecommendationOptions options,
        PerSeedScoringContext context,
        double offset)
    {
        if (budget <= 0 || tier.Count == 0)
        {
            return ImmutableList<MovieId>.Empty;
        }

        var candidates = tier.Select(item => new MmrCandidate(item.Library.Id, item.Score + offset, item.Features)).ToList();
        var order = ReferenceMmr(candidates, budget, options.MmrLambda, options, context.GenreWeights, context.KeywordCounts, int.MaxValue, int.MaxValue);
        return ReferenceGroup(candidates, order, selectedFeatures, budget, options, context.GenreWeights, context.KeywordCounts);
    }

    private static ImmutableList<MovieId> ReferenceMmr(
        IReadOnlyList<MmrCandidate> candidates,
        int take,
        double lambda,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        int maxPerBestSeed,
        int maxPerCollection)
    {
        var count = Math.Min(take, candidates.Count);
        var selected = new bool[candidates.Count];
        var maximumRedundancy = new double[candidates.Count];
        var picks = new List<MovieFeatures>(count);
        var seedCounts = new Dictionary<MovieId, int>();
        var collectionCounts = new Dictionary<int, int>();
        var builder = ImmutableList.CreateBuilder<MovieId>();
        while (builder.Count < count)
        {
            var chosen = ReferenceChooseNext(candidates, selected, maximumRedundancy, lambda, seedCounts, collectionCounts, maxPerBestSeed, maxPerCollection);
            if (chosen < 0)
            {
                break;
            }

            ReferenceTake(candidates[chosen], chosen, selected, picks, seedCounts, collectionCounts, builder);
            ReferenceUpdateRedundancy(candidates, selected, maximumRedundancy, picks[^1], options, genreWeights, keywordCounts);
        }

        return builder.ToImmutable();
    }

    private static int ReferenceChooseNext(
        IReadOnlyList<MmrCandidate> candidates,
        bool[] selected,
        double[] maximumRedundancy,
        double lambda,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        int maxPerBestSeed,
        int maxPerCollection)
    {
        var bestIndex = -1;
        var bestObjective = 0.0;
        for (var index = 0; index < candidates.Count; index++)
        {
            if (selected[index])
            {
                continue;
            }

            if (ReferenceIsCapped(candidates[index], seedCounts, collectionCounts, maxPerBestSeed, maxPerCollection))
            {
                selected[index] = true;
                continue;
            }

            var objective = ReferenceObjective(candidates[index], maximumRedundancy[index], lambda);
            if (ReferenceShouldReplace(candidates, index, objective, bestIndex, bestObjective))
            {
                bestIndex = index;
                bestObjective = objective;
            }
        }

        return bestIndex;
    }

    private static void ReferenceTake(
        MmrCandidate candidate,
        int index,
        bool[] selected,
        List<MovieFeatures> picks,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        ImmutableList<MovieId>.Builder builder)
    {
        selected[index] = true;
        builder.Add(candidate.MovieId);
        picks.Add(candidate.Features);
        if (candidate.BestSeedId is { } seedId)
        {
            seedCounts[seedId] = seedCounts.GetValueOrDefault(seedId) + 1;
        }

        if (candidate.Features.CollectionId is { } collectionId)
        {
            collectionCounts[collectionId] = collectionCounts.GetValueOrDefault(collectionId) + 1;
        }
    }

    private static bool ReferenceIsCapped(
        MmrCandidate candidate,
        Dictionary<MovieId, int> seedCounts,
        Dictionary<int, int> collectionCounts,
        int maxPerBestSeed,
        int maxPerCollection)
    {
        if (candidate.BestSeedId is { } seedId && seedCounts.GetValueOrDefault(seedId) >= maxPerBestSeed)
        {
            return true;
        }

        return candidate.Features.CollectionId is { } collectionId
            && collectionCounts.GetValueOrDefault(collectionId) >= maxPerCollection;
    }

    private static double ReferenceObjective(MmrCandidate candidate, double redundancy, double lambda) =>
        (lambda * candidate.Relevance) - ((1.0 - lambda) * redundancy);

    private static bool ReferenceShouldReplace(
        IReadOnlyList<MmrCandidate> candidates,
        int index,
        double objective,
        int bestIndex,
        double bestObjective) =>
        bestIndex < 0
        || objective > bestObjective
        || (objective.Equals(bestObjective) && candidates[index].MovieId.Value < candidates[bestIndex].MovieId.Value);

    private static void ReferenceUpdateRedundancy(
        IReadOnlyList<MmrCandidate> candidates,
        bool[] selected,
        double[] maximumRedundancy,
        MovieFeatures newest,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts)
    {
        for (var index = 0; index < candidates.Count; index++)
        {
            if (selected[index])
            {
                continue;
            }

            var similarity = SimilarityScorer.Score(candidates[index].Features, newest, options, genreWeights, keywordCounts).Score;
            if (similarity > maximumRedundancy[index])
            {
                maximumRedundancy[index] = similarity;
            }
        }
    }

    private static ImmutableList<MovieId> ReferenceGroup(
        IReadOnlyList<MmrCandidate> candidates,
        ImmutableList<MovieId> mmrOrder,
        MovieFeatures seedFeatures,
        int take,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts)
    {
        if (seedFeatures.CollectionId is not { } collectionId)
        {
            return mmrOrder;
        }

        var matches = candidates.Where(candidate => candidate.Features.CollectionId == collectionId).ToList();
        if (matches.Count == 0)
        {
            return mmrOrder;
        }

        var blockSize = Math.Min(Math.Min(SeedCollectionGrouper.MaximumBlockSize, take), matches.Count);
        var ranked = matches
            .Select(candidate => (candidate.MovieId, SimilarityScorer.Score(seedFeatures, candidate.Features, options, genreWeights, keywordCounts).Score))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.MovieId.Value)
            .Take(blockSize)
            .Select(item => item.MovieId)
            .ToList();
        if (ranked.Count == 0)
        {
            return mmrOrder;
        }

        return ReferenceCompose(ranked, mmrOrder, take);
    }

    private static ImmutableList<MovieId> ReferenceCompose(
        List<MovieId> block,
        ImmutableList<MovieId> mmrOrder,
        int take)
    {
        var builder = ImmutableList.CreateBuilder<MovieId>();
        var seen = new HashSet<MovieId>();
        foreach (var movieId in block.Concat(mmrOrder))
        {
            if (builder.Count >= take)
            {
                break;
            }

            if (seen.Add(movieId))
            {
                builder.Add(movieId);
            }
        }

        return builder.ToImmutable();
    }

    private sealed record RefScored(
        RecommendationLibraryEntry Library,
        MovieFeatures Features,
        double Score,
        ImmutableList<CriterionContribution> Breakdown,
        ImmutableList<Reason> Reasons,
        int Tier);
}
