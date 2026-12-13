using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class GetRecommendationRowsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_SeededEmptyFeed_HasSeedsTrueAndRowsEmpty()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var handler = NewHandler(new[] { seed }, [], _ => EmptyPage(0));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeTrue();
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_SeedlessLibrary_QualifyingRecentHasSeedsFalse()
    {
        // arrange
        var handler = NewHandler(
            [],
            [],
            _ => Page(
                [
                    Summary(10, "Newest"),
                    Summary(11, "Disliked New", review: Review.Disliked),
                    Summary(12, "Middle"),
                    Summary(13, "Oldest Recent"),
                ],
                totalCount: 4));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeFalse();
        result.Rows.Count.ShouldBe(1);
        var row = result.Rows[0];
        row.Kind.ShouldBe(RecommendationRowKind.Recent);
        row.Key.ShouldBe("recent");
        row.Subject.ShouldBeNull();
        row.Items.Select(item => item.Movie.Id.Value).ShouldBe([10, 12, 13]);
        row.Items.Select(item => item.Evidence).ShouldAllBe(evidence => evidence == null);
        row.SeeAll.ShouldNotBeNull();
        row.SeeAll.Sort.ShouldBe(MovieSort.Added);
        row.SeeAll.Direction.ShouldBe(SortDirection.Descending);
        row.SeeAll.Count.ShouldBe(4);
    }

    [Fact]
    public async Task Handle_LikedPendingOrVectorless_HasSeedsFalse()
    {
        // arrange
        var pending = Entry(
            1, "Pending Liked", watched: true, liked: true, pending: true, vector: PlotVector(1.0f));
        var vectorless = Entry(2, "Vectorless Liked", watched: true, liked: true);
        var handler = NewHandler([pending, vectorless], [], _ => EmptyPage(0));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeFalse();
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_DifferentSnapshotAndBrowseObservations_RecentOrderAndSeeAllCountsComeFromBrowse()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Genre One", genres: ["Drama"], rating: 9.0m),
            Entry(2, "Genre Two", genres: ["Drama"], rating: 8.5m),
            Entry(3, "Genre Three", genres: ["Drama"], rating: 8.0m),
            Entry(4, "Genre Four", genres: ["Drama"], rating: 7.5m),
        };
        var identities = entries
            .Select(entry => Identities(entry.Id.Value, [new RecommendationEntityIdentity(10, "Drama")]))
            .ToArray();
        var handler = NewHandler(
            entries,
            identities,
            query =>
            {
                if (query.Sort == MovieSort.Added)
                {
                    return query.Page.Number == 1
                        ? Page([Summary(9, "Browse Newest"), Summary(8, "Browse Middle"), Summary(7, "Browse Oldest")], totalCount: 9)
                        : EmptyPage(9);
                }

                return query.GenreIds.Contains(10) ? EmptyPage(7) : EmptyPage(0);
            });

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeFalse();
        var recent = result.Rows.Single(row => row.Kind.Equals(RecommendationRowKind.Recent));
        recent.Items.Select(item => item.Movie.Id.Value).ShouldBe([9, 8, 7]);
        recent.SeeAll.ShouldNotBeNull().Count.ShouldBe(9);

        var genreRow = result.Rows.Single(row => row.Kind.Equals(RecommendationRowKind.GenreToWatch));
        genreRow.Key.ShouldBe("genreToWatch:10");
        genreRow.Subject.ShouldBe(new RecommendationRowSubject(10, "Drama"));
        genreRow.Items.Select(item => item.Movie.Id.Value).ShouldBe([1, 2, 3, 4]);
        genreRow.SeeAll.ShouldNotBeNull();
        genreRow.SeeAll.GenreIds.ShouldNotBeNull().ShouldBe([10]);
        genreRow.SeeAll.DirectorId.ShouldBeNull();
        genreRow.SeeAll.ActorIds.ShouldBeNull();
        genreRow.SeeAll.Sort.ShouldBeNull();
        genreRow.SeeAll.Direction.ShouldBeNull();
        genreRow.SeeAll.Count.ShouldBe(7);
        result.Rows.SelectMany(row => row.Items).Select(item => item.Movie.Id.Value)
            .ShouldNotContain(999);
    }

    [Fact]
    public async Task Handle_LikedSeedWithHits_BecauseRowCarriesEvidenceAndSubject()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[]
        {
            seed,
            Entry(2, "Hit One", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(3, "Hit Two", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(4, "Hit Three", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(5, "Disliked Hit", review: Review.Disliked, genres: ["Drama"], vector: PlotVector(1.0f)),
        };
        var handler = NewHandler(entries, [], _ => EmptyPage(0));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeTrue();
        var row = result.Rows.Single(candidate => candidate.Kind.Equals(RecommendationRowKind.BecauseYouLiked));
        row.Key.ShouldBe("becauseYouLiked:1");
        row.Subject.ShouldBe(new RecommendationRowSubject(1, "Seed"));
        row.Items.Select(item => item.Movie.Id.Value).ShouldNotContain(5);
        row.Items.ShouldAllBe(item => item.Evidence != null);
        row.Items.Select(item => item.Movie.Id.Value).Distinct().Count().ShouldBe(row.Items.Count);
        result.Rows.SelectMany(candidate => candidate.Items)
            .Select(item => item.Movie.Id.Value).ShouldNotContain(5);
    }

    [Fact]
    public async Task Handle_ManySeedsCancelledAfterFirstSeedScore_NoLaterSeedScoredAndNoPartialFeed()
    {
        // arrange
        // Controlled scoring seam: the entries list cancels the token when the first
        // seed's scoring enumeration (the second enumeration overall, after the
        // eligibility scan) completes, so the handler must stop before seed two.
        using var source = new CancellationTokenSource();
        var seeds = new[]
        {
            Entry(1, "Seed One", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(2, "Seed Two", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(3, "Seed Three", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f)),
        };
        var entries = new CancellingEntries(seeds, source, cancelOnEnumeration: 2);
        var handler = NewHandler(entries, [], _ => EmptyPage(0));

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        entries.Enumerations.ShouldBe(2);
    }

    [Fact]
    public async Task Handle_PreCancelledToken_ThrowsBeforeAnyRead()
    {
        // arrange
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        var handler = NewHandler([], [], _ => EmptyPage(0), candidates);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        await candidates.DidNotReceive().GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    private static GetRecommendationRowsQueryHandler NewHandler(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities,
        Func<MovieQuery, PagedResult<MovieSummary>> browse,
        IRecommendationCandidateSource? candidateSource = null)
    {
        var candidates = candidateSource ?? Substitute.For<IRecommendationCandidateSource>();
        if (candidateSource is null)
        {
            candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(
                    new RecommendationLibrarySnapshot(entries, CrowdLinks.Empty)));
            candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(identities));
        }

        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long> { ["Drama"] = 10 })));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(browse(call.Arg<MovieQuery>())));

        var profileSource = Substitute.For<IRecommendationProfileSource>();
        profileSource.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationProfileInputs(
                [],
                ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)));

        var options = Microsoft.Extensions.Options.Options.Create(new RecommendationOptions { MinimumSimilarity = 0.0 });
        return new GetRecommendationRowsQueryHandler(
            candidates,
            catalog,
            profileSource,
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            options,
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
    }

    private static PagedResult<MovieSummary> EmptyPage(int totalCount) => Page([], totalCount);

    private static PagedResult<MovieSummary> Page(IReadOnlyList<MovieSummary> items, int totalCount) =>
        new([.. items], totalCount);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        IReadOnlyList<RecommendationEntityIdentity> genres) =>
        new(new MovieId(movieId), genres, [], []);

    private static MovieSummary Summary(int id, string title, Review? review = null) =>
        new(
            new MovieId(id),
            title,
            null,
            2020,
            100,
            8.0m,
            EnrichmentStatus.Enriched,
            false,
            false,
            review ?? Review.None);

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
        ImmutableArray<float> vector = default,
        decimal? rating = null,
        bool pending = false)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var features = new MovieFeatures(
            genres: genres ?? [],
            releaseYear: new ReleaseYear(2000, Now),
            runtime: new Runtime(100),
            imdbRating: rating is null ? new ImdbRating(8.0m) : new ImdbRating(rating.Value),
            plotEmbedding: vector.IsDefault ? null : vector);
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            2000,
            100,
            rating ?? 8.0m,
            pending ? EnrichmentStatus.Pending : EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }

    private sealed class CancellingEntries : IReadOnlyList<RecommendationLibraryEntry>
    {
        private readonly IReadOnlyList<RecommendationLibraryEntry> inner;
        private readonly CancellationTokenSource source;
        private readonly int cancelOnEnumeration;

        public CancellingEntries(
            IReadOnlyList<RecommendationLibraryEntry> inner,
            CancellationTokenSource source,
            int cancelOnEnumeration)
        {
            this.inner = inner;
            this.source = source;
            this.cancelOnEnumeration = cancelOnEnumeration;
        }

        public int Enumerations { get; private set; }

        public RecommendationLibraryEntry this[int index] => inner[index];

        public int Count => inner.Count;

        public IEnumerator<RecommendationLibraryEntry> GetEnumerator()
        {
            Enumerations++;
            return new CancellingEnumerator(this, Enumerations);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class CancellingEnumerator(
            CancellingEntries owner,
            int enumeration) : IEnumerator<RecommendationLibraryEntry>
        {
            private int index = -1;

            public RecommendationLibraryEntry Current => owner.inner[index];

            object IEnumerator.Current => Current;

            public bool MoveNext()
            {
                index++;
                if (index < owner.inner.Count)
                {
                    return true;
                }

                if (enumeration == owner.cancelOnEnumeration)
                {
                    owner.source.Cancel();
                }

                return false;
            }

            public void Reset() => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }
}
