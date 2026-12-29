using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Library;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class CachingGetRecommendationRowsQueryHandlerTests
{
    [Fact]
    public async Task Handle_SecondRequestSameVersion_DoesNotCallSourcesAgain()
    {
        // arrange
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationLibrarySnapshot([], CrowdLinks.Empty)));
        candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]));
        var handler = NewCachingHandler(candidates, new FakeVersionSource("v1"), new FakeTimeProvider());

        // act
        var first = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        var second = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        second.Rows.Count.ShouldBe(first.Rows.Count);
        System.Text.Json.JsonSerializer.Serialize(second)
            .ShouldBe(System.Text.Json.JsonSerializer.Serialize(first));
        await candidates.Received(1).GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_NewVersion_Recomputes()
    {
        // arrange
        var candidates = CountingCandidates();
        var versions = new FakeVersionSource("v1");
        var handler = NewCachingHandler(candidates, versions, new FakeTimeProvider());

        // act
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        versions.Version = "v2";
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        await candidates.Received(2).GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AfterMaxAge_Recomputes()
    {
        // arrange
        var candidates = CountingCandidates();
        var time = new FakeTimeProvider();
        var handler = NewCachingHandler(candidates, new FakeVersionSource("v1"), time);

        // act
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        time.Advance(RecommendationRowsCache.MaxAge);
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        await candidates.Received(2).GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ChangeDuringCalculation_StoredUnderReadVersionSoNextRequestRecomputes()
    {
        // arrange
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        var versions = new FakeVersionSource("v1");
        candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                versions.Version = "v2";
                return Task.FromResult(new RecommendationLibrarySnapshot([], CrowdLinks.Empty));
            });
        candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]));
        var handler = NewCachingHandler(candidates, versions, new FakeTimeProvider());

        // act
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        await candidates.Received(2).GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_CalculationFails_StoresNothing()
    {
        // arrange
        var candidates = new StubCandidates { FailuresRemaining = 1 };
        var handler = NewCachingHandler(candidates, new FakeVersionSource("v1"), new FakeTimeProvider());

        // act / assert
        await Should.ThrowAsync<InvalidOperationException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None));
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        candidates.LibraryCalls.ShouldBe(2);
    }

    [Fact]
    public async Task Handle_VersionQueryFails_PropagatesAndDoesNotCallSources()
    {
        // arrange
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        var versions = new FakeVersionSource("v1") { Failure = new InvalidOperationException("no version") };
        var handler = NewCachingHandler(candidates, versions, new FakeTimeProvider());

        // act / assert
        await Should.ThrowAsync<InvalidOperationException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None));
        await candidates.DidNotReceive().GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_CallerMutatesReturnedRows_CachedAnswerUnchanged()
    {
        // arrange
        var candidates = CountingCandidates();
        var handler = NewCachingHandler(candidates, new FakeVersionSource("v1"), new FakeTimeProvider());
        var first = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        if (first.Rows is List<RecommendationComposedRow> mutable)
        {
            mutable.Add(new RecommendationComposedRow(
                RecommendationRowKind.Recent, "bogus", null, null, false, []));
        }

        // act
        var second = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        second.Rows.ShouldAllBe(row => row.Key != "bogus");
    }

    [Fact]
    public async Task Handle_NullQuery_ThrowsArgumentNullExceptionAndDoesNotCallVersionSource()
    {
        // arrange
        var versions = new FakeVersionSource("v1");
        var handler = NewCachingHandler(CountingCandidates(), versions, new FakeTimeProvider());

        // act / assert
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        var exception = await Should.ThrowAsync<ArgumentNullException>(
            () => handler.HandleAsync(null!, CancellationToken.None));
        exception.ParamName.ShouldBe("query");
        versions.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(0, "inner")]
    [InlineData(1, "versionSource")]
    [InlineData(2, "cache")]
    [InlineData(3, "timeProvider")]
    [InlineData(4, "genreWeightsCache")]
    [InlineData(5, "keywordWeightsCache")]
    public async Task Handle_NullDependency_ThrowsArgumentNullExceptionWithMatchingParamName(
        int nullIndex, string expectedParamName)
    {
        // arrange
        var versions = new FakeVersionSource("v1");
        var time = new FakeTimeProvider();
        var genreCache = new GenreWeightsCache();
        var keywordCache = new KeywordWeightsCache();
        var handler = new CachingGetRecommendationRowsQueryHandler(
            nullIndex == 0 ? NullDependency<GetRecommendationRowsQueryHandler>() : NewInner(CountingCandidates(), genreCache, keywordCache),
            nullIndex == 1 ? NullDependency<IRecommendationRowsVersionSource>() : versions,
            nullIndex == 2 ? NullDependency<RecommendationRowsCache>() : new RecommendationRowsCache(),
            nullIndex == 3 ? NullDependency<FakeTimeProvider>() : time,
            nullIndex == 4 ? NullDependency<GenreWeightsCache>() : genreCache,
            nullIndex == 5 ? NullDependency<KeywordWeightsCache>() : keywordCache);

        // act / assert
        var exception = await Should.ThrowAsync<ArgumentNullException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None));
        exception.ParamName.ShouldBe(expectedParamName);
        versions.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Handle_TokenAlreadyCancelled_ThrowsAndDoesNotCallVersionSource()
    {
        // arrange
        var versions = new FakeVersionSource("v1");
        var handler = NewCachingHandler(CountingCandidates(), versions, new FakeTimeProvider());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), cancellation.Token));
        versions.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Handle_TokenCancelledWhileVersionIsRead_ThrowsInsteadOfReturningCachedAnswer()
    {
        // arrange
        var candidates = CountingCandidates();
        var versions = new FakeVersionSource("v1");
        var handler = NewCachingHandler(candidates, versions, new FakeTimeProvider());
        _ = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        var cancellation = new CancellationTokenSource();
        versions.CancelOnCall = cancellation;

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => handler.HandleAsync(new GetRecommendationRowsQuery(), cancellation.Token));
        await candidates.Received(1).GetLibraryFeaturesAsync(Arg.Any<CancellationToken>());
        versions.CancelOnCall = null;
        cancellation.Dispose();
    }

    private static T NullDependency<T>()
        where T : class =>
        // ReSharper disable once NullableWarningSuppressionIsUsed // deliberate null exercises the guard
        null!;

    private static IRecommendationCandidateSource CountingCandidates()
    {
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationLibrarySnapshot([], CrowdLinks.Empty)));
        candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]));
        return candidates;
    }

    [Fact]
    public async Task Handle_WeightsInvalidatedAfterNewVersionStored_RecomputesAndReturnsFreshAnswer()
    {
        // arrange
        var candidates = new StubCandidates { IncludeFreshEntry = false };
        var genreCache = new GenreWeightsCache();
        var keywordCache = new KeywordWeightsCache();
        var handler = NewCachingHandler(
            candidates, new FakeVersionSource("v2"), new FakeTimeProvider(), genreCache, keywordCache);

        // act
        var stale = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);
        candidates.IncludeFreshEntry = true;
        genreCache.Invalidate();
        keywordCache.Invalidate();
        var fresh = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        candidates.LibraryCalls.ShouldBe(2);
        stale.Rows.SelectMany(row => row.Items).Select(item => item.Movie.Title).ShouldNotContain("Fresh Film");
        fresh.Rows.SelectMany(row => row.Items).Select(item => item.Movie.Title).ShouldContain("Fresh Film");
    }

    private static CachingGetRecommendationRowsQueryHandler NewCachingHandler(
        IRecommendationCandidateSource candidates,
        FakeVersionSource versions,
        FakeTimeProvider time,
        GenreWeightsCache? genreCache = null,
        KeywordWeightsCache? keywordCache = null)
    {
        var sharedGenreCache = genreCache ?? new GenreWeightsCache();
        var sharedKeywordCache = keywordCache ?? new KeywordWeightsCache();
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(0, new Dictionary<string, long>())));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PagedResult<MovieSummary>([], 0)));
        var profileSource = Substitute.For<IRecommendationProfileSource>();
        var inner = new GetRecommendationRowsQueryHandler(
            candidates,
            catalog,
            profileSource,
            new GenreWeightsCalculator(catalog, sharedGenreCache),
            new KeywordWeightsCalculator(catalog, sharedKeywordCache),
            Microsoft.Extensions.Options.Options.Create(new RecommendationOptions()),
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
        return new CachingGetRecommendationRowsQueryHandler(
            inner, versions, new RecommendationRowsCache(), time, sharedGenreCache, sharedKeywordCache);
    }

    private static GetRecommendationRowsQueryHandler NewInner(
        IRecommendationCandidateSource candidates,
        GenreWeightsCache genreCache,
        KeywordWeightsCache keywordCache)
    {
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(0, new Dictionary<string, long>())));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PagedResult<MovieSummary>([], 0)));
        return new GetRecommendationRowsQueryHandler(
            candidates,
            catalog,
            Substitute.For<IRecommendationProfileSource>(),
            new GenreWeightsCalculator(catalog, genreCache),
            new KeywordWeightsCalculator(catalog, keywordCache),
            Microsoft.Extensions.Options.Options.Create(new RecommendationOptions()),
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
    }

    private sealed class StubCandidates : IRecommendationCandidateSource
    {
        public bool IncludeFreshEntry { get; set; }

        public int FailuresRemaining { get; set; }

        public int LibraryCalls { get; private set; }

        public Task<RecommendationLibrarySnapshot> GetLibraryFeaturesAsync(CancellationToken ct)
        {
            LibraryCalls++;
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw new InvalidOperationException("boom");
            }

            var entries = IncludeFreshEntry
                ? new[]
                {
                    FreshEntry(42, "Fresh Film", 9m),
                    FreshEntry(43, "Fresh Second", 8.5m),
                    FreshEntry(44, "Fresh Third", 8m),
                }
                : [];
            return Task.FromResult(new RecommendationLibrarySnapshot(entries, CrowdLinks.Empty));
        }

        private static RecommendationLibraryEntry FreshEntry(int id, string title, decimal rating) =>
            new(
                new MovieFeatures(genres: [], imdbRating: new ImdbRating(rating)),
                new MovieSummary(
                    new MovieId(id), title, null, null, null, rating,
                    EnrichmentStatus.Enriched, false, false, Review.None));

        public Task<IReadOnlyList<RecommendationLibraryEntryIdentities>> GetLibraryEntityIdentitiesAsync(
            CancellationToken ct) => Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]);

        public Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
            MovieId selectedMovieId, int? collectionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RecommendationCandidate>>([]);

        public Task<OutsideLibraryRecommendationSnapshot> GetOutsideLibraryRecommendationsAsync(
            CancellationToken ct) => throw new NotSupportedException();

        public Task RecordOutsideLibraryChoiceAsync(int tmdbId, OutsideLibraryChoice choice, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RemoveOutsideLibraryChoiceAsync(int tmdbId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeVersionSource(string version) : IRecommendationRowsVersionSource
    {
        public string Version { get; set; } = version;

        public Exception? Failure { get; set; }

        public int Calls { get; private set; }

        public CancellationTokenSource? CancelOnCall { get; set; }

        public Task<string> GetVersionAsync(CancellationToken ct)
        {
            Calls++;
            CancelOnCall?.Cancel();
            if (Failure is not null)
            {
                throw Failure;
            }

            return Task.FromResult(Version);
        }
    }
}
