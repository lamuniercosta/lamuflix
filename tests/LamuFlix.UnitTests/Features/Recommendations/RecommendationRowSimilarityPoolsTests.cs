using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowSimilarityPoolsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BuildCandidate_PartitionsUnwatchedBeforeWatchedPreservingRawOrderAndEvidence()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true);
        var rawHits = new[]
        {
            Hit(2, "Watched First", watched: true, score: 0.9, evidence: "Same director: A"),
            Hit(3, "Unwatched Second", score: 0.5, evidence: "Same genre: Drama"),
            Hit(4, "Watched Third", watched: true, score: 0.8),
            Hit(5, "Unwatched Fourth", score: 0.4),
            Hit(1, "Seed Itself", score: 1.0),
            Hit(6, "Disliked Hit", review: Review.Disliked, score: 0.95),
        };

        // act
        var row = RecommendationRowSimilarityPools.BuildCandidate(seed, rawHits);

        // assert
        row.ShouldNotBeNull();
        row.Kind.ShouldBe(RecommendationRowKind.BecauseYouLiked);
        row.Subject.ShouldBe(new RecommendationRowSubject(1, "Seed"));
        row.Key.ShouldBe("becauseYouLiked:1");
        row.SeeAll.ShouldBeNull();
        ItemIds(row).ShouldBe([3, 5, 2, 4]);
        row.Items[0].Evidence.ShouldBe("Same genre: Drama");
        row.Items[2].Evidence.ShouldBe("Same director: A");
        row.Items[3].Evidence.ShouldBeNull();
        row.Items[0].Score.ShouldBe(0.5);
        RecommendationRowSimilarityPools.HasUnwatchedHit(row).ShouldBeTrue();
    }

    [Fact]
    public void BuildCandidate_EmptyOrAllWatched_HandlesPoolAndRouting()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true);

        // act
        var empty = RecommendationRowSimilarityPools.BuildCandidate(seed, []);
        var allWatched = RecommendationRowSimilarityPools.BuildCandidate(
            seed,
            [Hit(2, "Watched", watched: true, score: 0.9)]);

        // assert
        empty.ShouldBeNull();
        allWatched.ShouldNotBeNull();
        RecommendationRowSimilarityPools.HasUnwatchedHit(allWatched).ShouldBeFalse();
    }

    [Fact]
    public async Task BuildForSeed_RealScorer_KeepsRawHitsSeparateFromOrderedPool()
    {
        // arrange
        var scorer = NewScorer(out var context);
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var unwatched = Entry(2, "Unwatched Hit", genres: ["Drama"], vector: PlotVector(1.0f));
        var watched = Entry(3, "Watched Hit", watched: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var disliked = Entry(4, "Disliked", review: Review.Disliked, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[] { seed, unwatched, watched, disliked };

        // act
        var pool = RecommendationRowSimilarityPools.BuildForSeed(
            seed,
            entries,
            scorer,
            await context,
            CancellationToken.None);

        // assert
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldContain(2);
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldContain(3);
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldNotContain(4);
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldNotContain(1);
        pool.Candidate.ShouldNotBeNull();
        ItemIds(pool.Candidate).ShouldBe([2, 3]);
        pool.Candidate.Items[0].Movie.IsWatched.ShouldBeFalse();
        pool.Candidate.Items[1].Movie.IsWatched.ShouldBeTrue();
    }

    [Fact]
    public async Task BuildForSeed_RealScorer_RawHitsEqualTake50EndpointResultInOrder() // T018
    {
        // arrange
        var scorer = NewScorer(out var contextTask);
        var context = await contextTask;
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new List<RecommendationLibraryEntry> { seed };
        for (var id = 2; id <= 61; id++)
        {
            entries.Add(Entry(id, $"Candidate {id}", genres: ["Drama"], vector: PlotVector(1.0f)));
        }

        // act
        var pool = RecommendationRowSimilarityPools.BuildForSeed(
            seed, entries, scorer, context, CancellationToken.None);
        var reference = scorer.ScoreSeed(seed.Features, entries, seed.Id, 50, context, CancellationToken.None);

        // assert
        reference.Count.ShouldBe(50);
        pool.RawHits.Count.ShouldBe(50);
        pool.RawHits.Select(hit => hit.Summary.Id).ShouldBe(reference.Select(hit => hit.Summary.Id));
        pool.RawHits.Select(hit => hit.Score).ShouldBe(reference.Select(hit => hit.Score));
        pool.RawHits.Select(hit => hit.Evidence).ShouldBe(reference.Select(hit => hit.Evidence));
    }

    [Fact]
    public async Task BuildForSeed_RealScorer_CandidatePoolIsStablePartitionOfRawHits() // T018
    {
        // arrange
        var scorer = NewScorer(out var contextTask);
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[]
        {
            seed,
            Entry(2, "Unwatched Strong", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(3, "Watched Strong", watched: true, genres: ["Drama", "Action"], vector: PlotVector(1.0f)),
            Entry(4, "Unwatched Weak", genres: ["Mystery"], vector: PlotVector(1.0f)),
            Entry(5, "Watched Weak", watched: true, genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(6, "Disliked Strong", review: Review.Disliked, genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(7, "Unwatched Mid", genres: ["Drama", "Comedy"], vector: PlotVector(1.0f)),
        };

        // act
        var pool = RecommendationRowSimilarityPools.BuildForSeed(
            seed, entries, scorer, await contextTask, CancellationToken.None);

        // assert
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldNotContain(1);
        pool.RawHits.Select(hit => hit.Summary.Id.Value).ShouldNotContain(6);
        pool.RawHits.ShouldContain(hit => hit.Summary.IsWatched);
        pool.RawHits.ShouldContain(hit => !hit.Summary.IsWatched);
        var expected = pool.RawHits.Where(hit => !hit.Summary.IsWatched)
            .Concat(pool.RawHits.Where(hit => hit.Summary.IsWatched))
            .Select(hit => hit.Summary.Id.Value).ToArray();
        pool.Candidate.ShouldNotBeNull();
        ItemIds(pool.Candidate).ShouldBe(expected);
        ItemIds(pool.Candidate).ShouldNotContain(1);
        ItemIds(pool.Candidate).ShouldNotContain(6);
    }

    [Fact]
    public async Task BuildForSeed_RealScorer_CarriesTopEvidenceThroughPartitionAndNullWhenNoEvidence() // T019
    {
        // arrange
        var options = new RecommendationOptions { MinimumSimilarity = 0.0 };
        var scorer = NewScorer(out var contextTask, options);
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[]
        {
            seed,
            Entry(2, "Unwatched Hit", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(3, "Watched Evidence Hit", watched: true, genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(4, "No Evidence Hit", genres: ["Mystery"]),
        };

        // act
        var pool = RecommendationRowSimilarityPools.BuildForSeed(
            seed, entries, scorer, await contextTask, CancellationToken.None);

        // assert
        pool.Candidate.ShouldNotBeNull();
        var rawById = pool.RawHits.ToDictionary(hit => hit.Summary.Id.Value);
        rawById[3].Evidence.ShouldNotBeEmpty();
        rawById[4].Evidence.ShouldBeEmpty();
        foreach (var item in pool.Candidate.Items)
        {
            var raw = rawById[item.Movie.Id.Value];
            item.Evidence.ShouldBe(raw.Evidence.Count > 0 ? raw.Evidence[0].Text : null);
            item.Score.ShouldBe(raw.Score);
        }

        var evidenceItem = pool.Candidate.Items.Single(item => item.Movie.Id.Value == 3);
        evidenceItem.Evidence.ShouldBe(rawById[3].Evidence[0].Text);
        evidenceItem.Evidence.ShouldNotBeNullOrWhiteSpace();
        pool.Candidate.Items.Single(item => item.Movie.Id.Value == 4).Evidence.ShouldBeNull();
        // the watched evidence hit partitions after every unwatched hit, text unchanged
        pool.Candidate.Items.Select(item => item.Movie.Id.Value).ShouldBe(
            pool.RawHits.Where(hit => !hit.Summary.IsWatched).Select(hit => hit.Summary.Id.Value)
                .Concat(pool.RawHits.Where(hit => hit.Summary.IsWatched).Select(hit => hit.Summary.Id.Value)));
    }

    [Fact]
    public void BuildForSeeds_CancelledToken_ThrowsBeforeScoring()
    {
        // arrange
        var scorer = NewScorer(out var contextTask);
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        using var source = new CancellationTokenSource();
        source.Cancel();

        // act / assert
        Should.Throw<OperationCanceledException>(() =>
            RecommendationRowSimilarityPools.BuildForSeeds(
                [seed],
                [seed],
                scorer,
                contextTask.GetAwaiter().GetResult(),
                source.Token));
    }

    private static PerSeedRecommendationScorer NewScorer(
        out Task<PerSeedScoringContext> context,
        RecommendationOptions? recommendationOptions = null)
    {
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long> { ["Drama"] = 10 })));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        var profileSource = Substitute.For<IRecommendationProfileSource>();
        profileSource.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationProfileInputs(
                [],
                ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)));
        var options = Microsoft.Extensions.Options.Options.Create(recommendationOptions ?? new RecommendationOptions());
        var scorer = new PerSeedRecommendationScorer(
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            profileSource,
            options,
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
        context = scorer.LoadContextAsync(false, new MovieId(1), CrowdLinks.Empty, CancellationToken.None);

        return scorer;
    }

    private static int[] ItemIds(RecommendationCandidateRow row) =>
        [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static RecommendedMovie Hit(
        int id,
        string title,
        bool watched = false,
        Review? review = null,
        double score = 0.5,
        string? evidence = null) =>
        new(
            Summary(id, title, watched, review ?? Review.None),
            score,
            evidence is null ? [] : [new RecommendationEvidence("Test", evidence, [])]);

    private static MovieSummary Summary(int id, string title, bool watched, Review review) =>
        new(
            new MovieId(id),
            title,
            null,
            2000,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            watched,
            review);

    private static ImmutableArray<float> PlotVector(float primary)
    {
        var builder = ImmutableArray.CreateBuilder<float>(EmbeddingDimensions.Value);
        for (var index = 0; index < EmbeddingDimensions.Value; index++)
        {
            builder.Add(index == 0 ? primary : 0.0f);
        }

        return builder.MoveToImmutable();
    }

    private static RecommendationLibraryEntry Entry(
        int id,
        string title,
        bool watched = false,
        bool liked = false,
        Review? review = null,
        string[]? genres = null,
        ImmutableArray<float> vector = default)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var features = new MovieFeatures(
            genres: genres ?? [],
            releaseYear: new ReleaseYear(2000, Now),
            runtime: new Runtime(100),
            imdbRating: new ImdbRating(8.0m),
            plotEmbedding: vector.IsDefault ? null : vector);
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            2000,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }
}
