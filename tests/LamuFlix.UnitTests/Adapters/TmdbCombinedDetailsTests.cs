using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Adapters;

public sealed class TmdbCombinedDetailsTests
{
    private const string KeywordsObject = """{"keywords":[{"id":2001,"name":" Dystopia "},{"id":9715,"name":"Superhero"}]}""";
    private const string SeparateKeywordsObject = """{"id":603,"keywords":[{"id":2001,"name":" Dystopia "},{"id":9715,"name":"Superhero"}]}""";
    private const string SeparateCreditsObject = """{"id":603,"cast":[{"id":6384,"name":"Keanu Reeves","order":0},{"id":6386,"name":"Carrie-Anne Moss","order":1}]}""";
    private const string CreditsObject = """{"cast":[{"id":6384,"name":"Keanu Reeves","order":0},{"id":6386,"name":"Carrie-Anne Moss","order":1}]}""";
    private const string RecommendationsObject = """{"page":1,"total_pages":1,"results":[{"id":604,"title":"The Matrix Reloaded","release_date":"2003-05-15","poster_path":"/reloaded.jpg"},{"id":605,"title":"The Matrix Revolutions"}]}""";
    private const string PtBrVideosBody = """{"id":603,"results":[{"key":"ptkeyptkey1","site":"YouTube","type":"Trailer","official":false,"iso_639_1":"pt","iso_3166_1":"BR"}]}""";
    private const string EnVideosBody = """{"id":603,"results":[{"key":"enkeyenkey1","site":"YouTube","type":"Trailer","official":true,"iso_639_1":"en","iso_3166_1":"US"}]}""";

    [Fact]
    public async Task FindAsync_CombinedDetails_MakesFourCallsAndMapsEverySignal()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        var provider = Provider(handler);

        // act
        var metadata = Metadata(await FindAsync(provider, TestContext.Current.CancellationToken));

        // assert
        handler.Paths.ShouldBe(["/3/find/tt0133093", "/3/movie/603", "/3/movie/603/videos", "/3/movie/603/videos"]);
        handler.Requests[1].Query.ShouldContain("append_to_response=keywords,credits,recommendations");
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        metadata.Signals.FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        metadata.Signals.OrderedCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"]);
        metadata.RecommendedTmdbIds.ShouldBe([604, 605]);
        metadata.TrailerKey.ShouldBe("ptkeyptkey1");
    }

    [Fact]
    public async Task FindAsync_CombinedAndSeparateCalls_MapTheSameResult()
    {
        // arrange
        var combinedHandler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        var separateHandler = Handler(Details(null, null, null));

        // act
        var combined = Metadata(await FindAsync(Provider(combinedHandler), TestContext.Current.CancellationToken));
        var separate = Metadata(await FindAsync(Provider(separateHandler), TestContext.Current.CancellationToken));

        // assert
        combinedHandler.Requests.Count.ShouldBe(4);
        separateHandler.Requests.Count.ShouldBe(7);
        combined.Title.ShouldBe(separate.Title);
        combined.TrailerKey.ShouldBe(separate.TrailerKey);
        combined.RecommendedTmdbIds.ShouldBe(separate.RecommendedTmdbIds);
        combined.Signals.ShouldBe(separate.Signals);
    }

    [Fact]
    public async Task FindAsync_MissingKeywords_FallsBackOnlyForKeywords()
    {
        // arrange
        var handler = Handler(Details(null, CreditsObject, RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(0);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_NullCredits_FallsBackOnlyForCredits()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, "null", RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(0);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_TwoPartsMissing_FallsBackForBothAndKeepsTheThird()
    {
        // arrange
        var handler = Handler(Details(null, CreditsObject, null));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().KeywordAvailability.ShouldBe(SignalAvailability.Available);
        metadata.RecommendedTmdbIds.ShouldBe([604, 605]);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(0);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_MalformedRecommendationsPart_FallsBackForRecommendations()
    {
        // arrange
        var malformed = """{"page":1,"results":[{"id":0,"title":"Broken"}]}""";
        var handler = Handler(Details(KeywordsObject, CreditsObject, malformed));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.RecommendedTmdbIds.ShouldBe([604, 605]);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_TypeMalformedCreditsPart_FallsBackAndKeepsTheMovie()
    {
        // arrange
        var malformed = """{"cast":[{"id":6384,"name":123}]}""";
        var handler = Handler(Details(KeywordsObject, malformed, RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Title.ShouldBe("The Matrix");
        metadata.Signals.ShouldNotBeNull().FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_TypeMalformedKeywordsPart_FallsBackForKeywords()
    {
        // arrange
        var malformed = """{"keywords":[{"id":"x","name":"Dystopia"}]}""";
        var handler = Handler(Details(malformed, CreditsObject, RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_EmptyAppendedLists_AreValidAndSkipEveryFallback()
    {
        // arrange
        var handler = Handler(Details(
            """{"keywords":[]}""",
            """{"cast":[]}""",
            """{"page":1,"results":[]}"""));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        var signals = metadata.Signals.ShouldNotBeNull();
        signals.KeywordAvailability.ShouldBe(SignalAvailability.KnownEmpty);
        signals.FullCastAvailability.ShouldBe(SignalAvailability.KnownEmpty);
        metadata.RecommendedTmdbIds.ShouldBeEmpty();
        handler.Paths.Count(path => path.EndsWith("/keywords", StringComparison.Ordinal)).ShouldBe(0);
        handler.Paths.Count(path => path.EndsWith("/credits", StringComparison.Ordinal)).ShouldBe(0);
        handler.Paths.Count(path => path.EndsWith("/recommendations", StringComparison.Ordinal)).ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_AppendedPartsWithRightId_AreAcceptedWithoutFallback()
    {
        // arrange
        var handler = Handler(Details(
            """{"id":603,"keywords":[{"id":2001,"name":"Dystopia"}]}""",
            """{"id":603,"cast":[{"id":6384,"name":"Keanu Reeves","order":0}]}""",
            RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia")]);
        metadata.Signals.FullCast.ShouldBe(["Keanu Reeves"]);
        handler.Requests.Count.ShouldBe(4);
    }

    [Fact]
    public async Task FindAsync_AppendedKeywordsWithWrongId_FallsBackOnlyForKeywords()
    {
        // arrange
        var wrongId = """{"id":999,"keywords":[{"id":2001,"name":"Wrong"}]}""";
        var handler = Handler(Details(wrongId, CreditsObject, RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(0);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_AppendedCreditsWithWrongId_FallsBackOnlyForCredits()
    {
        // arrange
        var wrongId = """{"id":999,"cast":[{"id":1,"name":"Wrong Person","order":0}]}""";
        var handler = Handler(Details(KeywordsObject, wrongId, RecommendationsObject));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Signals.ShouldNotBeNull().FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(0);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_SeparateKeywordsAndCreditsWithoutId_RemainUnavailable()
    {
        // arrange
        var handler = new RoutingHandler
        {
            DetailsBody = Details(null, null, null),
            SeparateKeywordsBody = """{"keywords":[{"id":2001,"name":"Dystopia"}]}""",
            SeparateCreditsBody = """{"cast":[{"id":6384,"name":"Keanu Reeves","order":0}]}""",
        };

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        var signals = metadata.Signals.ShouldNotBeNull();
        signals.KeywordAvailability.ShouldBe(SignalAvailability.Unavailable);
        signals.FullCastAvailability.ShouldBe(SignalAvailability.Unavailable);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_OuterDetailsIdDifferent_KeepsDetailsAndUsesSeparateSignalCalls()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject, outerId: 604));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Title.ShouldBe("The Matrix");
        metadata.TmdbId.ShouldBe(604);
        metadata.TrailerKey.ShouldBe("ptkeyptkey1");
        metadata.RecommendedTmdbIds.ShouldBe([604, 605]);
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        metadata.Signals.FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        handler.Requests.Count.ShouldBe(7);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_OuterDetailsIdMissing_KeepsDetailsAndUsesSeparateSignalCalls()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject, outerId: null));

        // act
        var metadata = Metadata(await FindAsync(Provider(handler), TestContext.Current.CancellationToken));

        // assert
        metadata.Title.ShouldBe("The Matrix");
        metadata.TmdbId.ShouldBeNull();
        metadata.RecommendedTmdbIds.ShouldBeNull();
        metadata.TrailerKey.ShouldBe("ptkeyptkey1");
        metadata.Signals.ShouldNotBeNull().Keywords.ShouldBe([new MovieKeyword(2001, "Dystopia"), new MovieKeyword(9715, "Superhero")]);
        metadata.Signals.FullCast.ShouldBe(["Keanu Reeves", "Carrie-Anne Moss"], ignoreOrder: true);
        handler.Requests.Count.ShouldBe(7);
        handler.Paths.Count(path => path == "/3/movie/603/keywords").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/credits").ShouldBe(1);
        handler.Paths.Count(path => path == "/3/movie/603/recommendations").ShouldBe(1);
    }

    [Theory]
    [InlineData(404, "", "not-found")]
    [InlineData(429, "", "rate-limited")]
    [InlineData(400, "", "invalid-response")]
    [InlineData(200, """{"success":false,"status_code":34,"status_message":"Not found"}""", "invalid-response")]
    [InlineData(200, "{ not json", "invalid-response")]
    public async Task FindAsync_EnrichedDetailsFailure_KeepsTheFailureKind(int statusCode, string body, string expected)
    {
        // arrange
        var handler = new RoutingHandler { DetailsStatus = (HttpStatusCode)statusCode, DetailsBody = body };
        var provider = Provider(handler);

        // act
        var result = await FindAsync(provider, TestContext.Current.CancellationToken);

        // assert
        switch (expected)
        {
            case "not-found":
                result.ShouldBeOfType<MetadataLookupResult.NotFound>();
                break;
            case "rate-limited":
                result.ShouldBeOfType<MetadataLookupResult.Failed>().Category.ShouldBe(EnrichmentFailureCategory.RateLimited);
                break;
            default:
                result.ShouldBeOfType<MetadataLookupResult.Failed>().Category.ShouldBe(EnrichmentFailureCategory.InvalidResponse);
                break;
        }

        handler.Paths.ShouldBe(["/3/find/tt0133093", "/3/movie/603"]);
    }

    [Fact]
    public async Task FindAsync_VideoCalls_RunAtTheSameTimeAndKeepCandidateOrder()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        handler.EnforceParallelVideos = true;
        var provider = Provider(handler);

        // act
        var metadata = Metadata(await FindAsync(provider, TestContext.Current.CancellationToken));

        // assert
        metadata.TrailerKey.ShouldBe("ptkeyptkey1");
        handler.VideoLanguagesStarted.ShouldBe(["pt-BR", "en"]);
    }

    [Fact]
    public async Task FindAsync_OneVideoCallFails_KeepsTheOtherLanguageTrailer()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        handler.PtBrVideosStatus = HttpStatusCode.InternalServerError;
        var provider = Provider(handler);

        // act
        var metadata = Metadata(await FindAsync(provider, TestContext.Current.CancellationToken));

        // assert
        metadata.Title.ShouldBe("The Matrix");
        metadata.TrailerKey.ShouldBe("enkeyenkey1");
    }

    [Fact]
    public async Task FindAsync_CancellationDuringDetails_Propagates()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        handler.DelayDetails = true;
        var provider = Provider(handler);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        // act
        var pending = provider.FindAsync(new MetadataLookup("The Matrix", null, new ImdbId("tt0133093")), cancellation.Token);

        // assert
        await Should.ThrowAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task FindAsync_CancellationDuringVideos_Propagates()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        handler.DelayVideos = true;
        var provider = Provider(handler);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        // act
        var pending = provider.FindAsync(new MetadataLookup("The Matrix", null, new ImdbId("tt0133093")), cancellation.Token);

        // assert
        await Should.ThrowAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task GetCollectionIdAsync_DoesNotGrowWithAppendedParts()
    {
        // arrange
        var handler = Handler(Details(KeywordsObject, CreditsObject, RecommendationsObject));
        var provider = Provider(handler);

        // act
        var collectionId = await provider.GetCollectionIdAsync(603, TestContext.Current.CancellationToken);

        // assert
        collectionId.ShouldBeNull();
        handler.Requests.ShouldHaveSingleItem();
        handler.Requests[0].Query.ShouldNotContain("append_to_response");
    }

    private static string Details(string? keywords, string? credits, string? recommendations, int? outerId = 603)
    {
        var first = outerId is { } id
            ? $$"""{"id":{{id}},"title":"The Matrix","overview":"Neo","release_date":"1999-03-30","runtime":136,"imdb_id":"tt0133093","original_language":"en"}"""
            : """{"title":"The Matrix","overview":"Neo","release_date":"1999-03-30","runtime":136,"imdb_id":"tt0133093","original_language":"en"}""";
        var parts = new List<string> { first };
        if (keywords is not null)
        {
            parts.Add($"\"keywords\":{keywords}");
        }

        if (credits is not null)
        {
            parts.Add($"\"credits\":{credits}");
        }

        if (recommendations is not null)
        {
            parts.Add($"\"recommendations\":{recommendations}");
        }

        var body = parts[0][1..^1];
        return parts.Count == 1 ? parts[0] : $"{{{body},{string.Join(",", parts.Skip(1))}}}";
    }

    private static RoutingHandler Handler(string detailsBody) => new() { DetailsBody = detailsBody };

    private static TmdbMetadataProvider Provider(RoutingHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost:9999/3/") },
            Microsoft.Extensions.Options.Options.Create(new TmdbOptions { Enabled = true, ApiKey = "key" }),
            Microsoft.Extensions.Options.Options.Create(new OmdbOptions()),
            TimeProvider.System,
            NullLogger<TmdbMetadataProvider>.Instance,
            new SecondaryMetadataProviderHealthState());

    private static Task<MetadataLookupResult> FindAsync(TmdbMetadataProvider provider, CancellationToken ct) =>
        provider.FindAsync(new MetadataLookup("The Matrix", null, new ImdbId("tt0133093")), ct);

    private static MovieMetadata Metadata(MetadataLookupResult result) =>
        result.ShouldBeOfType<MetadataLookupResult.Found>().Metadata;

    private sealed class RoutingHandler : HttpMessageHandler
    {
        private readonly object gate = new();
        private readonly TaskCompletionSource enVideosStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<Uri> Requests { get; } = [];

        public List<string> VideoLanguagesStarted { get; } = [];

        public required string DetailsBody { get; init; }

        public string SeparateKeywordsBody { get; init; } = SeparateKeywordsObject;

        public string SeparateCreditsBody { get; init; } = SeparateCreditsObject;

        public HttpStatusCode DetailsStatus { get; init; } = HttpStatusCode.OK;

        public HttpStatusCode PtBrVideosStatus { get; set; } = HttpStatusCode.OK;

        public bool EnforceParallelVideos { get; set; }

        public bool DelayDetails { get; set; }

        public bool DelayVideos { get; set; }

        public IReadOnlyList<string> Paths =>
        [
            .. Requests.Select(request => request.AbsolutePath),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri ?? throw new InvalidOperationException("The request URI is missing.");
            lock (gate)
            {
                Requests.Add(uri);
            }

            var path = uri.AbsolutePath;
            if (path.StartsWith("/3/find/", StringComparison.Ordinal))
            {
                return Respond(HttpStatusCode.OK, """{"movie_results":[{"id":603}]}""");
            }

            if (path == "/3/movie/603/keywords")
            {
                return Respond(HttpStatusCode.OK, SeparateKeywordsBody);
            }

            if (path == "/3/movie/603/credits")
            {
                return Respond(HttpStatusCode.OK, SeparateCreditsBody);
            }

            if (path == "/3/movie/603/recommendations")
            {
                return Respond(HttpStatusCode.OK, RecommendationsObject);
            }

            if (path == "/3/movie/603/videos")
            {
                return await VideosAsync(uri, ct);
            }

            if (path == "/3/movie/603")
            {
                if (DelayDetails)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }

                return Respond(DetailsStatus, DetailsBody);
            }

            return Respond(HttpStatusCode.InternalServerError, string.Empty);
        }

        private async Task<HttpResponseMessage> VideosAsync(Uri uri, CancellationToken ct)
        {
            var language = uri.Query.Contains("language=pt-BR", StringComparison.Ordinal) ? "pt-BR" : "en";
            lock (gate)
            {
                VideoLanguagesStarted.Add(language);
            }

            if (DelayVideos)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }

            if (EnforceParallelVideos && language == "en")
            {
                enVideosStarted.TrySetResult();
            }

            if (EnforceParallelVideos && language == "pt-BR")
            {
                try
                {
                    await enVideosStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                }
                catch (TimeoutException)
                {
                    return Respond(HttpStatusCode.InternalServerError, string.Empty);
                }
            }

            return language == "pt-BR"
                ? Respond(PtBrVideosStatus, PtBrVideosBody)
                : Respond(HttpStatusCode.OK, EnVideosBody);
        }

        private static HttpResponseMessage Respond(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body) };
    }
}
