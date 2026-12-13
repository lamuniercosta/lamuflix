// ReSharper disable NullableWarningSuppressionIsUsed // intentional null contract tests throughout this file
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

public sealed class RecommendationRowsMutationSurvivorTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CatalogPools_NullEntries_ThrowsArgumentNullForEveryPool()
    {
        // arrange / act / assert
        Should.Throw<ArgumentNullException>(() => RecommendationRowCatalogPools.Series(null!)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowCatalogPools.Short(null!)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowCatalogPools.HighlyRated(null!)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowCatalogPools.RomcomsLoved(null!)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowCatalogPools.HighestRated(null!)).ParamName.ShouldBe("entries");
    }

    [Fact]
    public void CatalogPools_RatingPrecedence_SummaryWinsWithFeaturesFallback()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Summary Low Features High", summaryRating: 7.0m, featuresRating: 9.0m),
            Entry(2, "Summary High Features Low", summaryRating: 9.0m, featuresRating: 7.0m),
            Entry(3, "Summary Null Features Rated", featuresRating: 8.0m),
            Entry(4, "Both Null"),
            Entry(5, "Summary Only", summaryRating: 8.5m),
        };

        // act
        var row = RecommendationRowCatalogPools.HighlyRated(entries);

        // assert
        row.ShouldNotBeNull();
        ItemIds(row).ShouldBe([2, 5, 3]);
    }

    [Fact]
    public void CatalogPools_ByRating_SameRatingAndTitle_OrderedByIdAscending()
    {
        // arrange
        var entries = new[]
        {
            Entry(5, "Same Title", summaryRating: 8.0m, featuresRating: 8.0m),
            Entry(3, "Same Title", summaryRating: 8.0m, featuresRating: 8.0m),
        };

        // act
        var row = RecommendationRowCatalogPools.HighlyRated(entries);

        // assert
        row.ShouldNotBeNull();
        ItemIds(row).ShouldBe([3, 5]);
    }

    [Fact]
    public void CatalogPools_RuntimePrecedence_FeaturesWinWithSummaryFallback()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Features Short", summaryRating: 9.0m, featuresRating: 9.0m, summaryRuntime: 150, featuresRuntime: 50),
            Entry(2, "Features Long", summaryRating: 9.9m, featuresRating: 9.9m, summaryRuntime: 50, featuresRuntime: 150),
            Entry(3, "Features Null", summaryRating: 8.0m, featuresRating: 8.0m, summaryRuntime: 50),
            Entry(4, "Both Null", summaryRating: 9.9m, featuresRating: 9.9m),
            Entry(5, "Features Ninety Nine", summaryRating: 7.0m, featuresRating: 7.0m, summaryRuntime: 100, featuresRuntime: 99),
        };

        // act
        var row = RecommendationRowCatalogPools.Short(entries);

        // assert
        row.ShouldNotBeNull();
        ItemIds(row).ShouldBe([1, 3, 5]);
    }

    [Fact]
    public void CatalogPools_Series_NullCollectionNameAsEmptyThenCollectionIdThenId()
    {
        // arrange
        var entries = new[]
        {
            Entry(31, "Same Collection Later Id", year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 10, collectionName: "Alpha"),
            Entry(51, "Null Name", year: 1990, summaryYear: 1990, featuresYear: 1990, collectionId: 50),
            Entry(21, "Alpha Collection Ten", year: 1990, summaryYear: 1990, featuresYear: 1990, collectionId: 10, collectionName: "Alpha"),
            Entry(52, "Empty Name", year: 1990, summaryYear: 1990, featuresYear: 1990, collectionId: 40, collectionName: string.Empty),
            Entry(30, "Same Collection Earlier Id", year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 10, collectionName: "Alpha"),
            Entry(20, "Alpha Collection Nine", year: 2005, summaryYear: 2005, featuresYear: 2005, collectionId: 9, collectionName: "Alpha"),
            Entry(1, "Watched Ten", watched: true, year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 10, collectionName: "Alpha"),
            Entry(2, "Watched Nine", watched: true, year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 9, collectionName: "Alpha"),
            Entry(3, "Watched Fifty", watched: true, year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 50),
            Entry(4, "Watched Forty", watched: true, year: 2000, summaryYear: 2000, featuresYear: 2000, collectionId: 40, collectionName: string.Empty),
        };

        // act
        var row = RecommendationRowCatalogPools.Series(entries);

        // assert
        row.ShouldNotBeNull();
        ItemIds(row).ShouldBe([52, 51, 20, 21, 30, 31]);
    }

    [Fact]
    public void EntityPools_NullArguments_ThrowArgumentNull()
    {
        // arrange
        var entries = new[] { Entry(1, "One") };

        // act / assert
        Should.Throw<ArgumentNullException>(() => RecommendationRowEntityPools.DecadeLoved(null!)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowEntityPools.GenreToWatch(null!, [])).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowEntityPools.GenreToWatch(entries, null!)).ParamName.ShouldBe("identities");
        Should.Throw<ArgumentNullException>(() => RecommendationRowEntityPools.Director(entries, null!)).ParamName.ShouldBe("identities");
    }

    [Fact]
    public void EntityPools_GenreItems_FilmWithMultipleGenresMatchesEachGenreRow()
    {
        // arrange
        var entries = new[] { Entry(1, "Multi Genre", summaryRating: 9.0m, featuresRating: 9.0m), Entry(2, "Comedy Only", summaryRating: 8.0m, featuresRating: 8.0m) };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama"), Facet(20, "Comedy")]),
            Identities(2, genres: [Facet(20, "Comedy")]),
        };

        // act
        var rows = RecommendationRowEntityPools.GenreToWatch(entries, identities);

        // assert
        rows.Select(row => row.Subject!.Id).ShouldBe([10, 20]);
        ItemIds(rows[0]).ShouldBe([1]);
        ItemIds(rows[1]).ShouldBe([1, 2]);
    }

    [Fact]
    public void EntityPools_People_ExactlyThreeFilmsEligibleOrderedByNameThenId()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Zed Liked", watched: true, liked: true), Entry(2, "Zed Two"), Entry(3, "Zed Three"),
            Entry(4, "Adam102 Liked", watched: true, liked: true), Entry(5, "Adam102 Two"), Entry(6, "Adam102 Three"),
            Entry(7, "Adam101 Liked", watched: true, liked: true), Entry(8, "Adam101 Two"), Entry(9, "Adam101 Three"),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(100, "Zed")]), Identities(2, directors: [Facet(100, "Zed")]), Identities(3, directors: [Facet(100, "Zed")]),
            Identities(4, directors: [Facet(102, "Adam")]), Identities(5, directors: [Facet(102, "Adam")]), Identities(6, directors: [Facet(102, "Adam")]),
            Identities(7, directors: [Facet(101, "Adam")]), Identities(8, directors: [Facet(101, "Adam")]), Identities(9, directors: [Facet(101, "Adam")]),
        };

        // act
        var rows = RecommendationRowEntityPools.Director(entries, identities);

        // assert
        rows.Select(row => row.Subject!.Id).ShouldBe([101, 102, 100]);
        rows.ShouldAllBe(row => row.Items.Count == 3);
    }

    [Fact]
    public void EntityPools_DecadeLoved_ReleaseYearFeaturesWinWithSummaryFallback()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Features Nineties", liked: true, summaryRating: 9.0m, featuresRating: 9.0m, summaryYear: 1985, featuresYear: 1995),
            Entry(2, "Summary Eighties", liked: true, summaryRating: 9.0m, featuresRating: 9.0m, summaryYear: 1985),
            Entry(3, "Features Eighties", liked: true, summaryRating: 8.0m, featuresRating: 8.0m, summaryYear: 1999, featuresYear: 1989),
            Entry(4, "Features Nineties Low", liked: true, summaryRating: 8.0m, featuresRating: 8.0m, featuresYear: 1991),
        };

        // act
        var rows = RecommendationRowEntityPools.DecadeLoved(entries);

        // assert
        rows.Select(row => row.Subject!.Id).ShouldBe([1980, 1990]);
        ItemIds(rows[0]).ShouldBe([2, 3]);
        ItemIds(rows[1]).ShouldBe([1, 4]);
    }

    [Fact]
    public void Composer_NullInput_ThrowsArgumentNullOnBothEntryPoints()
    {
        // arrange / act / assert
        Should.Throw<ArgumentNullException>(() => RecommendationRowComposer.OrderAndRoute(null!, CancellationToken.None)).ParamName.ShouldBe("input");
        Should.Throw<ArgumentNullException>(() => RecommendationRowComposer.Compose(null!, CancellationToken.None)).ParamName.ShouldBe("input");
    }

    [Fact]
    public void Composer_OrderAndRoute_PreCancelled_EntriesAreNotEnumerated()
    {
        // arrange
        var source = new CancellationTokenSource();
        source.Cancel();
        var entries = new CountingEntries([Entry(1, "One")], null);
        var input = new RecommendationRowFeedInput { Entries = entries };

        // act / assert
        Should.Throw<OperationCanceledException>(() => RecommendationRowComposer.OrderAndRoute(input, source.Token));
        entries.Enumerations.ShouldBe(0);
    }

    [Fact]
    public void Composer_BecauseOrdering_UnwatchedCountThenMaxScoreWithNullScoresLast()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            BecauseYouLiked =
            [
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(104, "Seed D"), Item(41, score: null), Item(42, score: null)),
                Cand(RecommendationRowKind.BecauseYouLiked, null, Item(61, score: 0.1)),
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(103, "Seed C"), Item(31, score: 0.1), Item(32, watched: true, score: 0.99), Item(33, watched: true, score: 0.99)),
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(102, "Seed B"), Item(21, score: 0.5), Item(22, score: 0.5)),
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(-1, string.Empty), Item(71, score: 0.1)),
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(101, "Seed A"), Item(11, score: 0.9), Item(12, score: 0.0)),
                Cand(RecommendationRowKind.BecauseYouLiked, Subject(105, "Seed E"), Item(51, score: 0.1), Item(52, watched: true, score: 0.1)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.BecausePicks.Select(SubjectIdOrSentinel).ShouldBe([101, 102, 104, 103, 105, -1, -999]);
    }

    [Fact]
    public void Composer_OrderPeople_LibraryCountBreaksLikedTieAheadOfName()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Liked One", liked: true), Entry(2, "Liked Two", liked: true), Entry(3, "Other"),
            Entry(4, "Liked Three", liked: true), Entry(5, "Liked Four", liked: true),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(200, "Zed")]), Identities(2, directors: [Facet(200, "Zed")]), Identities(3, directors: [Facet(200, "Zed")]),
            Identities(4, directors: [Facet(201, "Adam")]), Identities(5, directors: [Facet(201, "Adam")]),
        };
        var input = new RecommendationRowFeedInput
        {
            Entries = entries,
            Identities = identities,
            Director =
            [
                Cand(RecommendationRowKind.Director, Subject(201, "Adam"), Item(24, watched: true), Item(25, watched: true), Item(26, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(200, "Zed"), Item(21, watched: true), Item(22, watched: true), Item(23, watched: true)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.Director.Select(row => row.Subject!.Id).ShouldBe([200, 201]);
    }

    [Fact]
    public void Composer_OrderPeople_NameThenIdTieBreaksWithEqualStats()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Director =
            [
                Cand(RecommendationRowKind.Director, Subject(300, "Zed"), Item(31, watched: true), Item(32, watched: true), Item(33, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(302, "Adam"), Item(41, watched: true), Item(42, watched: true), Item(43, watched: true)),
                Cand(RecommendationRowKind.Director, Subject(301, "Adam"), Item(51, watched: true), Item(52, watched: true), Item(53, watched: true)),
            ],
        };

        // act
        var streams = RecommendationRowComposer.OrderAndRoute(input, CancellationToken.None);

        // assert
        streams.Director.Select(row => row.Subject!.Id).ShouldBe([301, 302, 300]);
    }

    [Fact]
    public void Compose_RewatchTail_ThirdActorRowInSkipTwoStreamIsPlaced()
    {
        // arrange
        var input = new RecommendationRowFeedInput
        {
            Actor =
            [
                Cand(RecommendationRowKind.Actor, Subject(301, "A301"), Item(31, watched: true), Item(32, watched: true), Item(33, watched: true)),
                Cand(RecommendationRowKind.Actor, Subject(302, "A302"), Item(34, watched: true), Item(35, watched: true), Item(36, watched: true)),
                Cand(RecommendationRowKind.Actor, Subject(303, "A303"), Item(37, watched: true), Item(38, watched: true), Item(39, watched: true)),
            ],
        };

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        rows.Select(row => row.Key).ShouldBe(["actor:301", "actor:302", "actor:303"]);
    }

    [Fact]
    public async Task SimilarityPools_NullArguments_ThrowArgumentNull()
    {
        // arrange
        var scorer = NewScorer(out var context);
        var seed = Entry(1, "Seed", watched: true, liked: true);
        var resolvedContext = await context;

        // act / assert
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildForSeed(null!, [], scorer, resolvedContext, CancellationToken.None)).ParamName.ShouldBe("seed");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildForSeed(seed, null!, scorer, resolvedContext, CancellationToken.None)).ParamName.ShouldBe("entries");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildForSeed(seed, [], null!, resolvedContext, CancellationToken.None)).ParamName.ShouldBe("scorer");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildForSeed(seed, [], scorer, null!, CancellationToken.None)).ParamName.ShouldBe("context");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildForSeeds(null!, [], scorer, resolvedContext, CancellationToken.None)).ParamName.ShouldBe("seeds");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildCandidate(null!, [])).ParamName.ShouldBe("seed");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.BuildCandidate(seed, null!)).ParamName.ShouldBe("rawHits");
        Should.Throw<ArgumentNullException>(() => RecommendationRowSimilarityPools.HasUnwatchedHit(null!)).ParamName.ShouldBe("candidate");
    }

    [Fact]
    public async Task SimilarityPools_BuildForSeed_PreCancelledWithEmptyEntries_Throws()
    {
        // arrange
        var scorer = NewScorer(out var context);
        var seed = Entry(1, "Seed", watched: true, liked: true);
        var resolvedContext = await context;
        var source = new CancellationTokenSource();
        await source.CancelAsync();

        // act / assert
        Should.Throw<OperationCanceledException>(() =>
            RecommendationRowSimilarityPools.BuildForSeed(seed, [], scorer, resolvedContext, source.Token));
    }

    [Fact]
    public async Task SeeAllTargets_NullCatalogAndPreCancelled_ThrowWithoutBrowse()
    {
        // arrange
        var catalog = Substitute.For<IMovieCatalog>();
        var source = new CancellationTokenSource();
        await source.CancelAsync();

        // act / assert
        (await Should.ThrowAsync<ArgumentNullException>(() => RecommendationSeeAllTargets.ForGenreAsync(null!, 10, CancellationToken.None))).ParamName.ShouldBe("catalog");
        await Should.ThrowAsync<OperationCanceledException>(() => RecommendationSeeAllTargets.ForGenreAsync(catalog, 10, source.Token));
        await catalog.DidNotReceive().BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PerSeed_LoadContext_GenreCancellationStopsBeforeKeywords()
    {
        // arrange
        var source = new CancellationTokenSource();
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            source.Cancel();
            return Task.FromResult(new GenreCounts(100, new Dictionary<string, long>()));
        });
        var profile = Substitute.For<IRecommendationProfileSource>();
        var scorer = NewScorer(catalog, profile, new RecommendationOptions());

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => scorer.LoadContextAsync(false, new MovieId(1), CrowdLinks.Empty, source.Token));
        await catalog.DidNotReceive().GetKeywordCountsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PerSeed_LoadContext_KeywordCancellationStopsBeforeProfile()
    {
        // arrange
        var source = new CancellationTokenSource();
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long>())));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            source.Cancel();
            return Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>()));
        });
        var profile = Substitute.For<IRecommendationProfileSource>();
        var scorer = NewScorer(catalog, profile, new RecommendationOptions());

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => scorer.LoadContextAsync(false, new MovieId(1), CrowdLinks.Empty, source.Token));
        await profile.DidNotReceive().GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PerSeed_LoadContext_ProfileCancellationThrowsInsteadOfReturningContext()
    {
        // arrange
        var source = new CancellationTokenSource();
        var catalog = Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long>())));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        var profile = Substitute.For<IRecommendationProfileSource>();
        profile.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            source.Cancel();
            return Task.FromResult(new RecommendationProfileInputs([], ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty));
        });
        var scorer = NewScorer(catalog, profile, new RecommendationOptions());

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => scorer.LoadContextAsync(false, new MovieId(1), CrowdLinks.Empty, source.Token));
    }

    [Fact]
    public async Task PerSeed_ScoreSeed_NullStrongReasonCriteria_ThrowsInvalidOptions()
    {
        // arrange
        var scorer = NewScorer(new SubstituteForCatalog(), new RecommendationOptions { MinimumSimilarity = 0.0, StrongReasonCriteria = null }, out var context);
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[] { seed, Entry(2, "Hit", genres: ["Drama"], vector: PlotVector(1.0f)) };
        var resolvedContext = await context;

        // act / assert
        Should.Throw<ArgumentOutOfRangeException>(() => scorer.ScoreSeed(seed.Features, entries, seed.Id, 10, resolvedContext, CancellationToken.None)).ParamName.ShouldBe("options");
    }

    [Fact]
    public async Task RowsHandler_NullQuery_ThrowsArgumentNull()
    {
        // arrange
        var handler = NewRowsHandler([], [], _ => EmptyPage(0));

        // act / assert
        (await Should.ThrowAsync<ArgumentNullException>(() => handler.HandleAsync(null!, CancellationToken.None))).ParamName.ShouldBe("query");
    }

    [Fact]
    public async Task RowsHandler_SelectedInLoad_ProfileIsLoadedWithEmptySelection()
    {
        // arrange
        var profile = Substitute.For<IRecommendationProfileSource>();
        profile.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationProfileInputs([], ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)));
        var seed = Entry(1, "Seed", watched: true, liked: true, genres: ["Drama"], vector: PlotVector(1.0f));
        var entries = new[]
        {
            seed,
            Entry(2, "Hit One", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(3, "Hit Two", genres: ["Drama"], vector: PlotVector(1.0f)),
            Entry(4, "Hit Three", genres: ["Drama"], vector: PlotVector(1.0f)),
        };
        var handler = NewRowsHandler(entries, [], _ => EmptyPage(0), profileSource: profile);

        // act
        await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        await profile.Received(1).GetProfileInputsAsync(
            Arg.Is<IReadOnlyCollection<MovieId>>(selection => selection.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RowsHandler_WrongLengthSeedVector_IsNotEligible()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true, vector: ImmutableArray.Create(1.0f, 0.0f));
        var handler = NewRowsHandler([seed], [], _ => EmptyPage(0));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeFalse();
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task RowsHandler_ZeroSeedVector_IsNotEligible()
    {
        // arrange
        var seed = Entry(1, "Seed", watched: true, liked: true, vector: PlotVector(0.0f));
        var handler = NewRowsHandler([seed], [], _ => EmptyPage(0));

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        result.HasSeeds.ShouldBeFalse();
        result.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task RowsHandler_DirectorActorAndGenreLovedRows_SeeAllAttachesByKind()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Director Liked", watched: true, liked: true),
            Entry(2, "Director Watched"),
            Entry(3, "Director Unwatched"),
            Entry(4, "Actor Liked", watched: true, liked: true),
            Entry(5, "Actor Watched"),
            Entry(6, "Actor Unwatched"),
            Entry(7, "Loved Seven", watched: true, liked: true),
            Entry(8, "Loved Eight", watched: true, liked: true),
            Entry(9, "Loved Nine", watched: true, liked: true),
            Entry(10, "Loved Ten", watched: true, liked: true),
        };
        entries[1] = Entry(2, "Director Watched", watched: true);
        entries[4] = Entry(5, "Actor Watched", watched: true);
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")], directors: [Facet(100, "Director A")]),
            Identities(2, directors: [Facet(100, "Director A")]),
            Identities(3, directors: [Facet(100, "Director A")]),
            Identities(4, actors: [Facet(300, "Actor A")]),
            Identities(5, actors: [Facet(300, "Actor A")]),
            Identities(6, actors: [Facet(300, "Actor A")]),
            Identities(7, genres: [Facet(10, "Drama")]),
            Identities(8, genres: [Facet(10, "Drama")]),
            Identities(9, genres: [Facet(10, "Drama")]),
            Identities(10, genres: [Facet(10, "Drama")]),
        };
        var handler = NewRowsHandler(
            entries,
            identities,
            query =>
            {
                if (query.DirectorId == 100)
                {
                    return EmptyPage(31);
                }

                return query.ActorIds.Contains(300) ? EmptyPage(32) : EmptyPage(0);
            });

        // act
        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), CancellationToken.None);

        // assert
        var director = result.Rows.Single(row => row.Kind.Equals(RecommendationRowKind.Director));
        director.SeeAll.ShouldNotBeNull();
        director.SeeAll!.DirectorId.ShouldBe(100);
        director.SeeAll.ActorIds.ShouldBeNull();
        director.SeeAll.Count.ShouldBe(31);
        var actor = result.Rows.Single(row => row.Kind.Equals(RecommendationRowKind.Actor));
        actor.SeeAll.ShouldNotBeNull();
        actor.SeeAll!.ActorIds.ShouldNotBeNull().ShouldBe([300]);
        actor.SeeAll.DirectorId.ShouldBeNull();
        actor.SeeAll.Count.ShouldBe(32);
        var genreLoved = result.Rows.Single(row => row.Kind.Equals(RecommendationRowKind.GenreLoved));
        genreLoved.SeeAll.ShouldBeNull();
    }

    [Fact]
    public async Task RowsHandler_LibraryCancellation_StopsBeforeIdentitiesRead()
    {
        // arrange
        var source = new CancellationTokenSource();
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            source.Cancel();
            return Task.FromResult(new RecommendationLibrarySnapshot([], CrowdLinks.Empty));
        });
        candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]));
        var handler = NewRowsHandler([], [], _ => EmptyPage(0), candidates: candidates);

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        await candidates.DidNotReceive().GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RowsHandler_IdentitiesCancellation_StopsBeforeSeedScan()
    {
        // arrange
        var source = new CancellationTokenSource();
        var entries = new CountingEntries([Entry(1, "Seed", watched: true, liked: true, vector: PlotVector(1.0f))], null);
        var candidates = Substitute.For<IRecommendationCandidateSource>();
        candidates.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationLibrarySnapshot(entries, CrowdLinks.Empty)));
        candidates.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            source.Cancel();
            return Task.FromResult<IReadOnlyList<RecommendationLibraryEntryIdentities>>([]);
        });
        var handler = NewRowsHandler(entries, [], _ => EmptyPage(0), candidates: candidates);

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        entries.Enumerations.ShouldBe(0);
    }

    [Fact]
    public async Task RowsHandler_RecentCancellation_StopsBeforePoolBuilding()
    {
        // arrange
        var source = new CancellationTokenSource();
        var entries = new CountingEntries([Entry(1, "Plain")], null);
        var handler = NewRowsHandler(
            entries,
            [],
            query =>
            {
                if (query.Sort == MovieSort.Added)
                {
                    source.Cancel();
                }

                return EmptyPage(0);
            });

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        entries.Enumerations.ShouldBe(1);
    }

    [Fact]
    public async Task RowsHandler_SeedScanCancellationAtEnd_StopsBeforeScoring()
    {
        // arrange
        var source = new CancellationTokenSource();
        var seed = Entry(1, "Seed", watched: true, liked: true, vector: PlotVector(1.0f));
        var entries = new CountingEntries([seed], source, cancelAtEnd: true);
        var catalog = Substitute.For<IMovieCatalog>();
        var handler = NewRowsHandler(entries, [], _ => EmptyPage(0), catalog: catalog);

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        entries.Enumerations.ShouldBe(1);
        await catalog.DidNotReceive().GetGenreCountsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RowsHandler_SeedScanCancellationMidScan_StopsBeforeNextSeed()
    {
        // arrange
        var source = new CancellationTokenSource();
        var entries = new CountingEntries(
            [
                Entry(1, "One", watched: true, liked: true, vector: PlotVector(1.0f)),
                Entry(2, "Two", watched: true, liked: true, vector: PlotVector(1.0f)),
                Entry(3, "Three", watched: true, liked: true, vector: PlotVector(1.0f)),
            ],
            source,
            cancelOnYield: 2);
        var handler = NewRowsHandler(entries, [], _ => EmptyPage(0));

        // act / assert
        await Should.ThrowAsync<OperationCanceledException>(() => handler.HandleAsync(new GetRecommendationRowsQuery(), source.Token));
        entries.Yielded.ShouldBe(2);
    }

    private static int SubjectIdOrSentinel(RecommendationCandidateRow row) => row.Subject?.Id ?? -999;

    private static int[] ItemIds(RecommendationCandidateRow row) => [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static RecommendationRowSubject Subject(int id, string name) => new(id, name);

    private static RecommendationEntityIdentity Facet(int id, string name) => new(id, name);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        RecommendationEntityIdentity[]? genres = null,
        RecommendationEntityIdentity[]? directors = null,
        RecommendationEntityIdentity[]? actors = null) =>
        new(new MovieId(movieId), genres ?? [], directors ?? [], actors ?? []);

    private static RecommendationRowItem Item(
        int id,
        bool watched = false,
        bool liked = false,
        double? score = null,
        string? evidence = null) =>
        new(
            new MovieSummary(
                new MovieId(id),
                $"Film {id}",
                null,
                2000,
                100,
                8.0m,
                EnrichmentStatus.Enriched,
                false,
                watched,
                liked ? Review.Liked : Review.None),
            evidence,
            score);

    private static RecommendationCandidateRow Cand(
        RecommendationRowKind kind,
        RecommendationRowSubject? subject,
        params RecommendationRowItem[] items) =>
        new(kind, subject, null, items);

    private sealed class SubstituteForCatalog : IMovieCatalog
    {
        public Task<PagedResult<MovieSummary>> BrowseAsync(MovieQuery query, CancellationToken ct) => Task.FromResult(new PagedResult<MovieSummary>([], 0));

        public Task<MovieDetails?> GetDetailsAsync(MovieId id, CancellationToken ct) => Task.FromResult<MovieDetails?>(null);

        public Task<IReadOnlyList<GenreFacet>> GetGenresAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<GenreFacet>>([]);

        public Task<IReadOnlyList<FolderCollectionFacet>> GetFolderCollectionsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<FolderCollectionFacet>>([]);

        public Task<GenreCounts> GetGenreCountsAsync(CancellationToken ct) => Task.FromResult(new GenreCounts(100, new Dictionary<string, long> { ["Drama"] = 10 }));

        public Task<KeywordCounts> GetKeywordCountsAsync(CancellationToken ct) => Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>()));

        public Task<IReadOnlyList<PersonFacet>> GetPeopleAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<PersonFacet>>([]);

        public Task<IReadOnlyList<DirectorFacet>> GetDirectorsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DirectorFacet>>([]);
    }

    private static PerSeedRecommendationScorer NewScorer(
        IMovieCatalog catalog,
        IRecommendationProfileSource profile,
        RecommendationOptions options)
    {
        return new PerSeedRecommendationScorer(
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            profile,
            Microsoft.Extensions.Options.Options.Create(options),
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
    }

    private static PerSeedRecommendationScorer NewScorer(
        out Task<PerSeedScoringContext> context,
        RecommendationOptions? options = null)
    {
        var scorer = NewScorer(new SubstituteForCatalog(), options ?? new RecommendationOptions { MinimumSimilarity = 0.0 }, out var loaded);
        context = loaded;
        return scorer;
    }

    private static PerSeedRecommendationScorer NewScorer(
        IMovieCatalog catalog,
        RecommendationOptions options,
        out Task<PerSeedScoringContext> context)
    {
        var profile = Substitute.For<IRecommendationProfileSource>();
        profile.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RecommendationProfileInputs([], ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)));
        var scorer = new PerSeedRecommendationScorer(
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            profile,
            Microsoft.Extensions.Options.Options.Create(options),
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
        context = scorer.LoadContextAsync(false, new MovieId(1), CrowdLinks.Empty, CancellationToken.None);
        return scorer;
    }

    private static GetRecommendationRowsQueryHandler NewRowsHandler(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities,
        Func<MovieQuery, PagedResult<MovieSummary>> browse,
        IRecommendationCandidateSource? candidates = null,
        IRecommendationProfileSource? profileSource = null,
        IMovieCatalog? catalog = null)
    {
        var candidateSource = candidates ?? Substitute.For<IRecommendationCandidateSource>();
        if (candidates is null)
        {
            candidateSource.GetLibraryFeaturesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new RecommendationLibrarySnapshot(entries, CrowdLinks.Empty)));
            candidateSource.GetLibraryEntityIdentitiesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(identities));
        }

        catalog ??= Substitute.For<IMovieCatalog>();
        catalog.GetGenreCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GenreCounts(100, new Dictionary<string, long> { ["Drama"] = 10 })));
        catalog.GetKeywordCountsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new KeywordCounts(0, new Dictionary<string, long>())));
        catalog.BrowseAsync(Arg.Any<MovieQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(browse(call.Arg<MovieQuery>())));

        var profile = profileSource ?? Substitute.For<IRecommendationProfileSource>();
        if (profileSource is null)
        {
            profile.GetProfileInputsAsync(Arg.Any<IReadOnlyCollection<MovieId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new RecommendationProfileInputs([], ImmutableDictionary<MovieId, ImmutableArray<float>>.Empty)));
        }

        return new GetRecommendationRowsQueryHandler(
            candidateSource,
            catalog,
            profile,
            new GenreWeightsCalculator(catalog, new GenreWeightsCache()),
            new KeywordWeightsCalculator(catalog, new KeywordWeightsCache()),
            Microsoft.Extensions.Options.Options.Create(new RecommendationOptions { MinimumSimilarity = 0.0 }),
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions()));
    }

    private static PagedResult<MovieSummary> EmptyPage(int totalCount) => new([], totalCount);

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
        decimal? summaryRating = null,
        decimal? featuresRating = null,
        int? summaryRuntime = null,
        int? featuresRuntime = null,
        int? summaryYear = null,
        int? featuresYear = null,
        int? year = null,
        int? collectionId = null,
        string? collectionName = null)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var resolvedSummaryYear = summaryYear ?? year ?? 2000;
        var resolvedFeaturesYear = featuresYear ?? year;
        var features = new MovieFeatures(
            genres: genres ?? [],
            releaseYear: resolvedFeaturesYear is null ? null : new ReleaseYear(resolvedFeaturesYear.Value, Now),
            runtime: featuresRuntime is null ? null : new Runtime(featuresRuntime.Value),
            imdbRating: featuresRating is null ? null : new ImdbRating(featuresRating.Value),
            plotEmbedding: vector.IsDefault ? null : vector,
            collectionId: collectionId,
            collectionName: collectionName);
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            resolvedSummaryYear,
            summaryRuntime,
            summaryRating,
            EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }

    private sealed class CountingEntries : IReadOnlyList<RecommendationLibraryEntry>
    {
        private readonly IReadOnlyList<RecommendationLibraryEntry> inner;
        private readonly CancellationTokenSource? source;
        private readonly int cancelOnYield;
        private readonly bool cancelAtEnd;

        public CountingEntries(
            IReadOnlyList<RecommendationLibraryEntry> inner,
            CancellationTokenSource? source,
            int cancelOnYield = 0,
            bool cancelAtEnd = false)
        {
            this.inner = inner;
            this.source = source;
            this.cancelOnYield = cancelOnYield;
            this.cancelAtEnd = cancelAtEnd;
        }

        public int Enumerations { get; private set; }

        public int Yielded { get; private set; }

        public RecommendationLibraryEntry this[int index] => inner[index];

        public int Count => inner.Count;

        public IEnumerator<RecommendationLibraryEntry> GetEnumerator()
        {
            Enumerations++;
            return new CountingEnumerator(this);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class CountingEnumerator(CountingEntries owner) : IEnumerator<RecommendationLibraryEntry>
        {
            private int index = -1;

            public RecommendationLibraryEntry Current => owner.inner[index];

            object IEnumerator.Current => Current;

            public bool MoveNext()
            {
                index++;
                if (index >= owner.inner.Count)
                {
                    if (owner.cancelAtEnd)
                    {
                        owner.source?.Cancel();
                    }

                    return false;
                }

                owner.Yielded++;
                if (owner.Yielded == owner.cancelOnYield)
                {
                    owner.source?.Cancel();
                }

                return true;
            }

            public void Reset() => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }
}
