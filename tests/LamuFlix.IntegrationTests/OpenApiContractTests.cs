using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using VerifyXunit;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class OpenApiContractTests(ApiHostFactory factory) : IClassFixture<ApiHostFactory>
{
    private const string DocumentRoute = "/openapi/v1.json";
    private const string ScalarDocumentReference = "openapi/v1.json";
    private const string ScalarRoute = "/scalar";
    private const string ScalarTitle = "Scalar API Reference";
    private const string HtmlMediaType = "text/html";
    private const string OpenApiVersionPrefix = "3.1";
    private const string HealthPathPrefix = "/health";
    private const string RootMarkerFileName = "Directory.Packages.props";
    private const int RootWalkLimit = 8;
    private const string CommittedBaselineRelativePath = "web/src/api/openapi.json";
    private const string DerivedSnapshotRelativePath =
        "tests/LamuFlix.IntegrationTests/Snapshots/OpenApiContractTests.DriftMatchesCommittedBaseline.verified.json";
    private const string SnapshotDirectory = "Snapshots";
    private const string SnapshotFileName = "OpenApiContractTests.DriftMatchesCommittedBaseline";
    private const string RegenerationSwitchName = "LAMUFLIX_REGENERATE_OPENAPI";
    private const string RegenerationSwitchValue = "true";
    private const string RegenerationSkipReason =
        "Regeneration writes tracked baseline files; set LAMUFLIX_REGENERATE_OPENAPI=true locally to enable it. CI never sets it.";

    private static readonly string[] ExpectedOperations =
    [
        "GET /api/movies",
        "GET /api/movies/{id}",
        "GET /api/movies/{id}/thumbnail",
        "GET /api/movies/{id}/stream",
        "GET /api/movies/{id}/stream/hls/index.m3u8",
        "GET /api/movies/{id}/stream/hls/init.mp4",
        "GET /api/movies/{id}/stream/hls/seg-{segment}.m4s",
        "GET /api/subtitles/languages",
        "GET /api/movies/{id}/subtitles",
        "GET /api/movies/{id}/subtitles/search",
        "GET /api/movies/{id}/subtitles/{trackId}/content",
        "POST /api/movies/{id}/subtitles/download",
        "GET /api/movies/{id}/subtitles/sidecar",
        "GET /api/movies/{id}/recommendations",
        "GET /api/recommendations/for-you",
        "GET /api/recommendations/rows",
        "GET /api/recommendations/not-in-library",
        "PUT /api/recommendations/not-in-library/{tmdbId}/choice",
        "DELETE /api/recommendations/not-in-library/{tmdbId}/choice",
        "DELETE /api/movies/{id}",
        "POST /api/movies/import",
        "GET /api/movies/import/candidates",
        "POST /api/movies/import/library",
        "POST /api/movies/rescan",
        "POST /api/movies/{id}/rescan",
        "POST /api/movies/{id}/enrichment",
        "PUT /api/movies/{id}/imdb",
        "POST /api/movies/{id}/watchlist",
        "DELETE /api/movies/{id}/watchlist",
        "POST /api/movies/{id}/play",
        "GET /api/playback/capabilities",
        "GET /api/genres",
        "GET /api/folder-collections",
        "GET /api/people",
        "GET /api/directors",
        "POST /api/movies/{id}/watched",
        "DELETE /api/movies/{id}/watched",
        "POST /api/movies/{id}/not-interested",
        "DELETE /api/movies/{id}/not-interested",
        "PUT /api/movies/{id}/review",
        "GET /api/version",
        "GET /api/status",
        "POST /api/status/live",
    ];

    private static readonly string[] ExpectedSchemas =
    [
        "BrowseMoviesResponse",
        "MovieDetailsResponse",
        "RecommendedMovieDto",
        "RecommendationSeedDto",
        "RecommendationSeedSignal",
        "RecommendationEvidenceDto",
        "OutsideLibraryRecommendationResponseDto",
        "OutsideLibrarySeedResponseDto",
        "OutsideLibraryFacetsResponseDto",
        "OutsideLibrarySeedFacetResponseDto",
        "OutsideLibraryDecadeFacetResponseDto",
        "RecommendationRowsDto",
        "RecommendationRowDto",
        "RecommendationRowSubjectDto",
        "RecommendationRowSeeAllDto",
        "RecommendationRowItemDto",
        "OutsideLibraryRecommendationsResponseDto",
        "GenreDto",
        "FolderCollectionDto",
        "PersonDto",
        "DirectorDto",
        "SubtitleTrackDto",
        "SubtitleSearchResponse",
        "SubtitleSearchCandidateDto",
        "SubtitleQuotaDto",
        "SubtitleProviderOutcomeDto",
        "SubtitleDownloadAvailabilityDto",
        "SubtitleDownloadRequest",
        "SubtitleDownloadResponse",
        "StatusResponse",
        "StatusCheck",
        "StatusState",
        "StatusKind",
    ];

    private static readonly string[] OperationMethods =
        ["get", "post", "put", "patch", "delete", "head", "options", "trace"];

    public static TheoryData<string> DocumentationRoutes => new() { DocumentRoute, ScalarRoute };

    [Fact]
    public async Task Document_DevelopmentHost_ServesOpenApi31WithTheExpectedBusinessOperations()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var version = parsed.RootElement.GetProperty("openapi").GetString();
        version.ShouldNotBeNull();
        version.ShouldStartWith(OpenApiVersionPrefix);
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        OperationsWithResponses(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        ResponseStatuses(parsed.RootElement).Where(status => !IsStatusCode(status)).ShouldBeEmpty();
        ExpectedSchemas.Except(Schemas(parsed.RootElement)).ShouldBeEmpty();
        PathNames(parsed.RootElement).ShouldNotContain(path => path.StartsWith(HealthPathPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Document_GetMovieThumbnail_DocumentsJpegSuccessAndProblemDetailsNotFound()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/thumbnail")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetMovieThumbnail");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Stream the cached thumbnail JPEG for a movie.");

        var parameter = operation.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("id");
        parameter.GetProperty("in").GetString().ShouldBe("path");
        parameter.GetProperty("required").GetBoolean().ShouldBeTrue();
        parameter.GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        parameter.GetProperty("schema").GetProperty("format").GetString().ShouldBe("int32");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "404"], ignoreOrder: true);
        var success = responses.GetProperty("200").GetProperty("content");
        success.EnumerateObject().Select(content => content.Name).ShouldBe(["image/jpeg"]);
        var successSchema = success.GetProperty("image/jpeg").GetProperty("schema");
        successSchema.GetProperty("type").GetString().ShouldBe("string");
        successSchema.GetProperty("format").GetString().ShouldBe("byte");

        var problem = responses.GetProperty("404").GetProperty("content")
            .GetProperty("application/problem+json").GetProperty("schema");
        problem.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
    }

    [Fact]
    public async Task Document_GetMovieStream_DocumentsBinaryStreamSuccessesExplicit416AndFrozenProblems()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/stream")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("StreamMovie");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Stream the primary video file of a movie.");

        var parameter = operation.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("id");
        parameter.GetProperty("in").GetString().ShouldBe("path");
        parameter.GetProperty("required").GetBoolean().ShouldBeTrue();
        parameter.GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        parameter.GetProperty("schema").GetProperty("format").GetString().ShouldBe("int32");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "206", "416", "400", "403", "404", "409", "500"], ignoreOrder: true);
        foreach (var status in new[] { "200", "206" })
        {
            var content = responses.GetProperty(status).GetProperty("content");
            content.EnumerateObject().Select(item => item.Name).ShouldBe(["application/octet-stream"]);
            var schema = ResolveSchema(parsed.RootElement, content.GetProperty("application/octet-stream").GetProperty("schema"));
            SchemaTypes(schema).ShouldContain("string");
            schema.GetProperty("format").GetString().ShouldBe("binary");
        }

        responses.GetProperty("416").TryGetProperty("content", out _).ShouldBeFalse();
        foreach (var status in new[] { "400", "403", "404", "409", "500" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    [Fact]
    public async Task Document_HlsRoutes_DocumentTheFrozenProblemCatalogAndContentTypes()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var paths = parsed.RootElement.GetProperty("paths");

        // assert
        var expected = new Dictionary<string, (string OperationId, string ContentType)>
        {
            ["/api/movies/{id}/stream/hls/index.m3u8"] = ("GetHlsPlaylist", "application/vnd.apple.mpegurl"),
            ["/api/movies/{id}/stream/hls/init.mp4"] = ("GetHlsInit", "video/mp4"),
            ["/api/movies/{id}/stream/hls/seg-{segment}.m4s"] = ("GetHlsSegment", "video/iso.segment"),
        };
        foreach (var (path, (operationId, contentType)) in expected)
        {
            var operation = paths.GetProperty(path).GetProperty("get");
            operation.GetProperty("operationId").GetString().ShouldBe(operationId);
            var success = operation.GetProperty("responses").GetProperty("200").GetProperty("content");
            success.TryGetProperty(contentType, out _).ShouldBeTrue($"{path} must document {contentType}.");
        }

        var descriptions = new List<string>();
        foreach (var path in expected.Keys)
        {
            descriptions.AddRange(paths.GetProperty(path).GetProperty("get").GetProperty("responses")
                .EnumerateObject()
                .Select(response => response.Value.GetProperty("description").GetString() ?? string.Empty));
        }

        descriptions.AddRange(paths.GetProperty("/api/movies/{id}/stream").GetProperty("get")
            .GetProperty("responses").EnumerateObject()
            .Select(response => response.Value.GetProperty("description").GetString() ?? string.Empty));
        foreach (var type in new[]
        {
            "/problems/stream-direct-play",
            "/problems/stream-hls-required",
            "/problems/stream-preparing",
            "/problems/stream-busy",
            "/problems/stream-generation-failed",
            "/problems/stream-not-found",
        })
        {
            descriptions.ShouldContain(description => description.Contains(type, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Document_GetMovieSubtitleSearch_DocumentsTheRankedCandidatesEnvelope()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles/search")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("SearchMovieSubtitles");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Search the subtitle provider for ranked candidates in one supported language.");

        var parameters = operation.GetProperty("parameters").EnumerateArray().ToArray();
        parameters.Select(parameter => parameter.GetProperty("name").GetString())
            .ShouldBe(["id", "language"], ignoreOrder: true);
        var language = parameters.Single(parameter => parameter.GetProperty("name").GetString() == "language");
        language.GetProperty("in").GetString().ShouldBe("query");
        language.GetProperty("required").GetBoolean().ShouldBeTrue();
        language.GetProperty("schema").GetProperty("type").GetString().ShouldBe("string");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "400", "403", "404", "409", "422", "429", "500", "502", "504"], ignoreOrder: true);
        responses.GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleSearchResponse");
        responses.GetProperty("200").GetProperty("content").GetProperty("text/event-stream")
            .GetProperty("schema").GetProperty("oneOf")
            .EnumerateArray().Select(item => item.GetProperty("$ref").GetString())
            .ShouldBe(
            [
                "#/components/schemas/SubtitleProviderSettledEventDto",
                "#/components/schemas/SubtitleSearchStreamCompletedDto",
            ],
            ignoreOrder: true);
        foreach (var status in new[] { "400", "403", "404", "409", "422", "429", "500", "502", "504" })
        {
            responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema")
                .GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }

        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var response = schemas.GetProperty("SubtitleSearchResponse");
        response.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["candidates", "quota", "downloadAvailability", "providers"], ignoreOrder: true);
        response.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["candidates", "quota", "downloadAvailability", "providers"], ignoreOrder: true);
        response.GetProperty("properties").GetProperty("providers").GetProperty("items")
            .GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleProviderOutcomeDto");

        var candidate = schemas.GetProperty("SubtitleSearchCandidateDto");
        candidate.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(
            [
                "candidateId", "language", "releaseName", "matchPercent", "downloadCount", "providerId", "hashMatch",
            ],
            ignoreOrder: true);

        var outcome = schemas.GetProperty("SubtitleProviderOutcomeDto");
        outcome.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["providerId", "state", "reason", "quota"], ignoreOrder: true);
        outcome.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["providerId", "state", "reason", "quota"], ignoreOrder: true);

        var quota = schemas.GetProperty("SubtitleQuotaDto");
        quota.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["remainingDownloads", "resetAtUtc"], ignoreOrder: true);

        var availability = schemas.GetProperty("SubtitleDownloadAvailabilityDto");
        availability.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["enabled", "reason"], ignoreOrder: true);
    }

    [Fact]
    public async Task Document_PostMovieSubtitleDownload_DocumentsCandidateBodyAndTrackEnvelope()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles/download")
            .GetProperty("post");
        operation.GetProperty("operationId").GetString().ShouldBe("DownloadMovieSubtitle");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Download one selected subtitle candidate into the movie Subs folder.");

        var parameter = operation.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("id");
        parameter.GetProperty("in").GetString().ShouldBe("path");
        parameter.GetProperty("required").GetBoolean().ShouldBeTrue();

        var requestSchema = ResolveSchema(
            parsed.RootElement,
            operation.GetProperty("requestBody").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema"));
        requestSchema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["candidateId"]);
        requestSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["candidateId"]);

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["201", "400", "403", "404", "409", "422", "429", "500", "502", "504"], ignoreOrder: true);
        responses.GetProperty("201").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleDownloadResponse");
        foreach (var status in new[] { "400", "403", "404", "409", "422", "429", "500", "502", "504" })
        {
            responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema")
                .GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }

        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var response = schemas.GetProperty("SubtitleDownloadResponse");
        response.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["track", "quota"], ignoreOrder: true);
        response.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["track", "quota"], ignoreOrder: true);
        response.GetProperty("properties").GetProperty("track").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleTrackDto");
    }

    [Fact]
    public async Task Document_GetMovieSubtitles_DocumentsTheTrackArrayAndFrozenProblems()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("ListMovieSubtitleTracks");
        operation.GetProperty("summary").GetString().ShouldBe(
            "List the eligible sidecar subtitle tracks of a movie.");

        var parameter = operation.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("id");
        parameter.GetProperty("in").GetString().ShouldBe("path");
        parameter.GetProperty("required").GetBoolean().ShouldBeTrue();
        parameter.GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        parameter.GetProperty("schema").GetProperty("format").GetString().ShouldBe("int32");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "400", "403", "404", "500"], ignoreOrder: true);
        var successSchema = responses.GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        successSchema.GetProperty("type").GetString().ShouldBe("array");
        successSchema.GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleTrackDto");
        foreach (var status in new[] { "400", "403", "404", "500" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }

        var dto = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("SubtitleTrackDto");
        dto.GetProperty("type").GetString().ShouldBe("object");
        dto.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(
                ["id", "label", "language", "isDefault", "provider", "releaseName"],
                ignoreOrder: true);
        var properties = dto.GetProperty("properties");
        properties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(
                ["id", "label", "language", "isDefault", "provider", "releaseName"],
                ignoreOrder: true);
        properties.GetProperty("id").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("label").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("language").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("isDefault").GetProperty("type").GetString().ShouldBe("boolean");
        SchemaTypes(properties.GetProperty("provider")).ShouldBe(["null", "string"], ignoreOrder: true);
        SchemaTypes(properties.GetProperty("releaseName")).ShouldBe(["null", "string"], ignoreOrder: true);
    }

    [Fact]
    public async Task Document_GetMovieSubtitleContent_DocumentsTextVttSuccessAndFrozenProblems()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles/{trackId}/content")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetMovieSubtitleContent");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Serve one eligible sidecar subtitle track converted to WebVTT.");

        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                parameter => parameter.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("OpenAPI parameter is missing a name."),
                StringComparer.Ordinal);
        parameters.Keys.ShouldBe(["id", "trackId"], ignoreOrder: true);
        parameters["id"].GetProperty("in").GetString().ShouldBe("path");
        parameters["id"].GetProperty("required").GetBoolean().ShouldBeTrue();
        parameters["trackId"].GetProperty("in").GetString().ShouldBe("path");
        parameters["trackId"].GetProperty("required").GetBoolean().ShouldBeTrue();
        parameters["trackId"].GetProperty("schema").GetProperty("type").GetString().ShouldBe("string");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "400", "403", "404", "422", "500"], ignoreOrder: true);
        var success = responses.GetProperty("200").GetProperty("content");
        success.EnumerateObject().Select(content => content.Name).ShouldBe(["text/vtt; charset=utf-8"]);
        success.GetProperty("text/vtt; charset=utf-8").GetProperty("schema").GetProperty("type").GetString()
            .ShouldBe("string");
        foreach (var status in new[] { "400", "403", "404", "422", "500" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    [Fact]
    public async Task Document_RetiredPrepareRoute_IsAbsentFromTheContract()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        parsed.RootElement.GetProperty("paths").TryGetProperty(
            "/api/movies/{id}/subtitles/prepare",
            out _).ShouldBeFalse();
        parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .TryGetProperty("SubtitlePrepareResponse", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Document_GetMovieSubtitleSidecar_DocumentsRawBytesSuccessAndFrozenProblems()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles/sidecar")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetMovieSubtitleSidecar");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Serve the existing exact-basename sidecar subtitle of a movie without acquisition.");

        var parameter = operation.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("id");
        parameter.GetProperty("in").GetString().ShouldBe("path");
        parameter.GetProperty("required").GetBoolean().ShouldBeTrue();
        parameter.GetProperty("schema").GetProperty("type").GetString().ShouldBe("string");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "400", "403", "404", "422", "500"], ignoreOrder: true);
        var success = responses.GetProperty("200").GetProperty("content");
        success.EnumerateObject().Select(content => content.Name).ShouldBe(["application/x-subrip"]);
        var successSchema = success.GetProperty("application/x-subrip").GetProperty("schema");
        successSchema.GetProperty("type").GetString().ShouldBe("string");
        successSchema.GetProperty("format").GetString().ShouldBe("byte");
        foreach (var status in new[] { "400", "403", "404", "422", "500" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    [Fact]
    public async Task Document_EnrichmentStatusSchema_IsStringEnumOfTheFourWireNames()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var schema = parsed.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("EnrichmentStatus");

        // assert
        schema.GetProperty("type").GetString().ShouldBe("string");
        schema.GetProperty("enum").EnumerateArray().Select(item => item.GetString()).ShouldBe(
            ["Pending", "Enriched", "NotFound", "Failed"]);
    }

    [Fact]
    public async Task Document_EnrichmentStatusChangedDto_IsAComponentSchemaWithoutARestOperation()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        PathNames(parsed.RootElement).ShouldNotContain(
            path => path.Contains("/hubs", StringComparison.Ordinal));
        schemas.TryGetProperty("EnrichmentStatusChangedDto", out var dto).ShouldBeTrue(
            "components.schemas must expose the hub payload EnrichmentStatusChangedDto.");
        SchemaTypes(dto).ShouldContain("object");
        dto.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["id", "enrichmentStatus"], ignoreOrder: true);
        var properties = dto.GetProperty("properties");
        properties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["id", "enrichmentStatus"], ignoreOrder: true);
        SchemaTypes(properties.GetProperty("id")).ShouldContain("integer");

        var statusSchema = ResolveSchema(parsed.RootElement, properties.GetProperty("enrichmentStatus"));
        SchemaTypes(statusSchema).ShouldContain("string");
        statusSchema.GetProperty("enum").EnumerateArray().Select(item => item.GetString()).ShouldBe(
            ["Pending", "Enriched", "NotFound", "Failed"]);
    }

    [Fact]
    public async Task Document_MovieResponseSchemas_RequireTheIsInWatchlistBoolean()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");

        // assert
        foreach (var name in new[] { "MovieSummaryResponse", "MovieDetailsResponse" })
        {
            var schema = schemas.GetProperty(name);
            schema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
                .ShouldContain("isInWatchlist");
            schema.GetProperty("properties").GetProperty("isInWatchlist").GetProperty("type").GetString()
                .ShouldBe("boolean");
        }
    }

    [Fact]
    public async Task Document_MovieResponseSchemas_RequireReviewAsANameString()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");

        // assert
        foreach (var name in new[] { "MovieSummaryResponse", "MovieDetailsResponse", "RecommendedMovieDto" })
        {
            var schema = schemas.GetProperty(name);
            schema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
                .ShouldContain("review");
            schema.GetProperty("properties").GetProperty("review").GetProperty("type").GetString()
                .ShouldBe("string");
        }
    }

    [Fact]
    public async Task Document_MovieMetadataResponse_RequiresAboutFieldsWithTheQ2Shape()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var schema = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("MovieMetadataResponse");
        var required = schema.GetProperty("required").EnumerateArray()
            .Select(item => item.GetString())
            .ToList();
        required.ShouldContain("writers");
        required.ShouldContain("genres");
        required.ShouldContain("collectionName");
        var properties = schema.GetProperty("properties");
        foreach (var name in new[] { "writers", "genres" })
        {
            properties.TryGetProperty(name, out var field).ShouldBeTrue($"MovieMetadataResponse must document {name}.");
            SchemaTypes(ResolveSchema(parsed.RootElement, field)).ShouldContain("array");
            field.GetProperty("items").GetProperty("type").GetString().ShouldBe("string");
        }

        properties.TryGetProperty("collectionName", out var collection).ShouldBeTrue(
            "MovieMetadataResponse must document collectionName.");
        SchemaTypes(ResolveSchema(parsed.RootElement, collection)).ShouldBe(["null", "string"], ignoreOrder: true);
    }

    [Fact]
    public async Task Document_SetMovieReview_DocumentsRawStringBodyAndTheFrozenStatusMatrix()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/review")
            .GetProperty("put");

        // assert
        operation.GetProperty("operationId").GetString().ShouldBe("SetMovieReview");
        var requestSchema = ResolveSchema(
            parsed.RootElement,
            operation.GetProperty("requestBody").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema"));
        requestSchema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldContain("review");
        requestSchema.GetProperty("properties").GetProperty("review").GetProperty("type").EnumerateArray()
            .Select(item => item.GetString()).ShouldContain("string");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["204", "400", "404", "422"], ignoreOrder: true);
        responses.GetProperty("204").TryGetProperty("content", out _).ShouldBeFalse();
        foreach (var status in new[] { "400", "404", "422" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    [Fact]
    public async Task Document_BrowseMovies_RequiresCanonicalQueryKeysWithWireEnumsAndBounds()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);
        var operation = parsed.RootElement.GetProperty("paths").GetProperty("/api/movies").GetProperty("get");
        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                parameter => parameter.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("OpenAPI parameter is missing a name."),
                StringComparer.Ordinal);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        parameters.Keys.ShouldBe(
            [
                "Text",
                "GenreIds",
                "ActorIds",
                "DirectorId",
                "RuntimeMin",
                "RuntimeMax",
                "RuntimeIncludeUnknown",
                "YearMin",
                "YearMax",
                "MinRating",
                "MaxRating",
                "Statuses",
                "InWatchlist",
                "FolderCollection",
                "sort",
                "direction",
                "page",
                "pageSize",
            ],
            ignoreOrder: true);
        RequiredQuery(parameters["sort"]).ShouldBeTrue();
        RequiredQuery(parameters["direction"]).ShouldBeTrue();
        RequiredQuery(parameters["page"]).ShouldBeTrue();
        RequiredQuery(parameters["pageSize"]).ShouldBeTrue();
        parameters["sort"].GetProperty("schema").GetProperty("type").GetString().ShouldBe("string");
        parameters["sort"].GetProperty("schema").GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["Title", "Year", "Rating", "Runtime", "Added"]);
        parameters["direction"].GetProperty("schema").GetProperty("type").GetString().ShouldBe("string");
        parameters["direction"].GetProperty("schema").GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["Ascending", "Descending"]);
        parameters["page"].GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        parameters["page"].GetProperty("schema").GetProperty("minimum").GetInt32().ShouldBe(1);
        parameters["pageSize"].GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        parameters["pageSize"].GetProperty("schema").GetProperty("minimum").GetInt32().ShouldBe(1);
        parameters["pageSize"].GetProperty("schema").GetProperty("maximum").GetInt32().ShouldBe(100);
    }

    [Fact]
    public async Task Document_GetRecommendations_DocumentsOptionalTakeBoundsDtoArrayAndProblemResponses()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/recommendations")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetRecommendations");
        operation.GetProperty("summary").GetString().ShouldBe("Get recommendations for a library movie");

        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                parameter => parameter.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("OpenAPI parameter is missing a name."),
                StringComparer.Ordinal);
        parameters.Keys.ShouldContain("id");
        var take = parameters["take"];
        OptionalQuery(take);
        take.GetProperty("description").GetString().ShouldBe(
            "The inclusive upper bound is the configured RecommendationOptions.CandidatePoolSize, which caps take and does not size any candidate load.");
        var takeSchema = take.GetProperty("schema");
        takeSchema.GetProperty("type").GetString().ShouldBe("integer");
        takeSchema.GetProperty("default").GetInt32().ShouldBe(10);
        takeSchema.GetProperty("minimum").GetInt32().ShouldBe(1);
        takeSchema.TryGetProperty("maximum", out _).ShouldBeFalse();

        var responses = operation.GetProperty("responses");
        var successSchema = responses.GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        successSchema.GetProperty("type").GetString().ShouldBe("array");
        successSchema.GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendedMovieDto");
        foreach (var status in new[] { "400", "404" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }

        var dto = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("RecommendedMovieDto");
        var expectedPropertyNames = new[]
        {
            "id",
            "title",
            "posterUrl",
            "releaseYear",
            "runtime",
            "imdbRating",
            "enrichmentStatus",
            "isInWatchlist",
            "isWatched",
            "isNotInterested",
            "review",
            "score",
            "evidence",
        };
        string[] expectedOptionalNames = ["seed", "startedCollectionId"];
        var expectedRequiredNames = expectedPropertyNames;
        dto.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(expectedRequiredNames, ignoreOrder: true);
        var properties = dto.GetProperty("properties");
        properties.EnumerateObject().Select(property => property.Name)
            .ShouldBe([.. expectedPropertyNames, .. expectedOptionalNames], ignoreOrder: true);
        var startedCollectionIdType = properties.GetProperty("startedCollectionId").GetProperty("type")
            .EnumerateArray().Select(item => item.GetString()).ToArray();
        startedCollectionIdType.ShouldContain("null");
        startedCollectionIdType.ShouldContain("integer");
        properties.GetProperty("evidence").GetProperty("type").GetString().ShouldBe("array");
        properties.GetProperty("evidence").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendationEvidenceDto");
        properties.GetProperty("seed").GetProperty("oneOf").EnumerateArray()
            .Select(item => item.TryGetProperty("$ref", out var reference) ? reference.GetString() : item.GetProperty("type").GetString())
            .ShouldBe(["null", "#/components/schemas/RecommendationSeedDto"]);
        var evidenceDto = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("RecommendationEvidenceDto");
        evidenceDto.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["criterion", "text", "matchedNames"], ignoreOrder: true);
        evidenceDto.GetProperty("properties").GetProperty("criterion").GetProperty("type").GetString().ShouldBe("string");
        evidenceDto.GetProperty("properties").GetProperty("text").GetProperty("type").GetString().ShouldBe("string");
        evidenceDto.GetProperty("properties").GetProperty("matchedNames").GetProperty("type").GetString().ShouldBe("array");
        evidenceDto.GetProperty("properties").GetProperty("matchedNames").GetProperty("items")
            .GetProperty("type").GetString().ShouldBe("string");
        var seedDto = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("RecommendationSeedDto");
        seedDto.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["movieId", "title", "signal"], ignoreOrder: true);
        seedDto.GetProperty("properties").GetProperty("signal").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendationSeedSignal");
        var seedSignal = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("RecommendationSeedSignal");
        seedSignal.GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["liked", "watched", "watchlist"]);
        properties.GetProperty("enrichmentStatus").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/EnrichmentStatus");
        properties.GetProperty("score").GetProperty("type").EnumerateArray().Select(item => item.GetString())
            .ShouldContain("number");
    }

    [Fact]
    public async Task Document_GetForYouRecommendations_DocumentsPageEnvelopeAndProblemResponses()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/recommendations/for-you")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetForYouRecommendations");
        operation.GetProperty("summary").GetString().ShouldBe(
            "Get personalized recommendations from the taste profile");

        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                parameter => parameter.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("OpenAPI parameter is missing a name."),
                StringComparer.Ordinal);
        var take = parameters["take"];
        OptionalQuery(take);
        take.GetProperty("description").GetString().ShouldBe(
            "The inclusive upper bound is the configured RecommendationOptions.CandidatePoolSize, which caps take and does not size any candidate load.");
        var takeSchema = take.GetProperty("schema");
        takeSchema.GetProperty("type").GetString().ShouldBe("integer");
        takeSchema.GetProperty("default").GetInt32().ShouldBe(10);
        takeSchema.GetProperty("minimum").GetInt32().ShouldBe(1);
        takeSchema.TryGetProperty("maximum", out _).ShouldBeFalse();

        var offset = parameters["offset"];
        OptionalQuery(offset);
        offset.GetProperty("schema").GetProperty("type").GetString().ShouldBe("integer");
        offset.GetProperty("schema").GetProperty("default").GetInt32().ShouldBe(0);
        offset.GetProperty("schema").GetProperty("minimum").GetInt32().ShouldBe(0);
        var exclude = parameters["exclude"];
        OptionalQuery(exclude);
        if (exclude.TryGetProperty("style", out var style))
        {
            style.GetString().ShouldBe("form");
        }
        if (exclude.TryGetProperty("explode", out var explode))
        {
            explode.GetBoolean().ShouldBeTrue();
        }
        exclude.GetProperty("schema").GetProperty("type").GetString().ShouldBe("array");
        exclude.GetProperty("schema").GetProperty("items").GetProperty("type").GetString()
            .ShouldBe("integer");

        var responses = operation.GetProperty("responses");
        var successSchema = responses.GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        successSchema.GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/ForYouRecommendationsPageDto");
        var pageSchema = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("ForYouRecommendationsPageDto");
        pageSchema.GetProperty("type").GetString().ShouldBe("object");
        pageSchema.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["items", "hasMore", "hasSeeds"], ignoreOrder: true);
        var pageProperties = pageSchema.GetProperty("properties");
        pageProperties.GetProperty("items").GetProperty("type").GetString().ShouldBe("array");
        pageProperties.GetProperty("items").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendedMovieDto");
        pageProperties.GetProperty("hasMore").GetProperty("type").GetString().ShouldBe("boolean");
        pageProperties.GetProperty("hasSeeds").GetProperty("type").GetString().ShouldBe("boolean");
        foreach (var status in new[] { "400", "422" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    [Fact]
    public async Task Document_GetRecommendationRows_DocumentsEnvelopeAndKindStringSchema()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/recommendations/rows")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetRecommendationRows");
        operation.GetProperty("summary").GetString().ShouldBe("Get the composed For You rows feed");
        if (operation.TryGetProperty("parameters", out var parameters))
        {
            parameters.EnumerateArray().ShouldBeEmpty();
        }

        var responses = operation.GetProperty("responses");
        var successSchema = responses.GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        successSchema.GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendationRowsDto");

        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var envelope = schemas.GetProperty("RecommendationRowsDto");
        envelope.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["hasSeeds", "rows"], ignoreOrder: true);
        var envelopeProperties = envelope.GetProperty("properties");
        envelopeProperties.GetProperty("hasSeeds").GetProperty("type").GetString().ShouldBe("boolean");
        envelopeProperties.GetProperty("rows").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/RecommendationRowDto");

        var row = schemas.GetProperty("RecommendationRowDto");
        row.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["key", "kind", "rewatch", "subject", "seeAll", "items"], ignoreOrder: true);
        var rowProperties = row.GetProperty("properties");
        var kind = rowProperties.GetProperty("kind");
        kind.TryGetProperty("$ref", out _).ShouldBeFalse();
        kind.GetProperty("type").GetString().ShouldBe("string");
        var kindValues = kind.GetProperty("enum").EnumerateArray().ToList();
        kindValues.ShouldAllBe(value => value.ValueKind == JsonValueKind.String);
        kindValues.Select(value => value.GetString()).ShouldBe(
            [
                "series", "becauseYouLiked", "recent", "short", "genreToWatch", "highlyRated",
                "romcomsLoved", "genreLoved", "director", "actor", "highestRated", "decadeLoved",
            ],
            ignoreOrder: true);

        var item = schemas.GetProperty("RecommendationRowItemDto");
        var itemProperties = item.GetProperty("properties");
        itemProperties.GetProperty("movie").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/MovieSummaryResponse");
        var evidenceRaw = itemProperties.GetProperty("evidence").GetRawText();
        evidenceRaw.ShouldContain("string");
        evidenceRaw.ShouldContain("null");

        var subject = schemas.GetProperty("RecommendationRowSubjectDto");
        subject.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["id", "name"], ignoreOrder: true);

        var seeAll = schemas.GetProperty("RecommendationRowSeeAllDto");
        seeAll.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["count"], ignoreOrder: true);
        var seeAllProperties = seeAll.GetProperty("properties");
        seeAllProperties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["genreIds", "directorId", "actorIds", "sort", "direction", "count"], ignoreOrder: true);
        var seeAllSort = seeAllProperties.GetProperty("sort");
        seeAllSort.GetProperty("type").GetString().ShouldBe("string");
        seeAllSort.GetProperty("enum").EnumerateArray().Select(value => value.GetString()).ShouldBe(["Added"]);
        var seeAllDirection = seeAllProperties.GetProperty("direction");
        seeAllDirection.GetProperty("type").GetString().ShouldBe("string");
        seeAllDirection.GetProperty("enum").EnumerateArray().Select(value => value.GetString()).ShouldBe(["Descending"]);
    }

    [Fact]
    public async Task Document_GetOutsideLibraryRecommendations_DocumentsPagedEnvelopeAndParameters()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        Operations(parsed.RootElement).ShouldBe(ExpectedOperations, ignoreOrder: true);
        var paths = parsed.RootElement.GetProperty("paths");
        var operation = paths
            .GetProperty("/api/recommendations/not-in-library")
            .GetProperty("get");
        operation.GetProperty("operationId").GetString().ShouldBe("GetOutsideLibraryRecommendations");

        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                parameter => parameter.GetProperty("name").GetString()
                    ?? throw new InvalidOperationException("OpenAPI parameter is missing a name."),
                StringComparer.Ordinal);
        parameters.Keys.ShouldBe(["page", "pageSize", "sort", "seed", "decade"], ignoreOrder: true);
        parameters.ShouldNotContainKey("batch");
        foreach (var parameter in parameters.Values)
        {
            OptionalQuery(parameter);
        }

        var pageSchema = parameters["page"].GetProperty("schema");
        pageSchema.GetProperty("type").GetString().ShouldBe("integer");
        pageSchema.GetProperty("default").GetInt32().ShouldBe(1);
        pageSchema.GetProperty("minimum").GetInt32().ShouldBe(1);
        (pageSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("Positive Int32");

        var pageSizeSchema = parameters["pageSize"].GetProperty("schema");
        pageSizeSchema.GetProperty("type").GetString().ShouldBe("integer");
        pageSizeSchema.GetProperty("default").GetInt32().ShouldBe(20);
        pageSizeSchema.GetProperty("minimum").GetInt32().ShouldBe(1);
        pageSizeSchema.GetProperty("maximum").GetInt32().ShouldBe(100);

        var sortSchema = parameters["sort"].GetProperty("schema");
        sortSchema.GetProperty("type").GetString().ShouldBe("string");
        sortSchema.GetProperty("default").GetString().ShouldBe("match");
        sortSchema.GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["match", "title", "year"], ignoreOrder: true);

        var seedSchema = parameters["seed"].GetProperty("schema");
        seedSchema.GetProperty("type").GetString().ShouldBe("array");
        var seedItems = seedSchema.GetProperty("items");
        seedItems.GetProperty("type").GetString().ShouldBe("string");
        seedItems.GetProperty("pattern").GetString().ShouldBe("^(movie|tmdb):[1-9][0-9]*$");
        (seedSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("movie:<id>");
        (seedSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("tmdb:<id>");
        (seedSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("Repeatable");

        var decadeSchema = parameters["decade"].GetProperty("schema");
        decadeSchema.GetProperty("type").GetString().ShouldBe("array");
        var decadeItems = decadeSchema.GetProperty("items");
        decadeItems.GetProperty("type").GetString().ShouldBe("integer");
        decadeItems.GetProperty("minimum").GetInt32().ShouldBe(1000);
        decadeItems.GetProperty("maximum").GetInt32().ShouldBe(9990);
        (decadeSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("four-digit");
        (decadeSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("divisible by ten");
        (decadeSchema.GetProperty("description").GetString() ?? string.Empty).ShouldContain("Repeatable");

        var responses = operation.GetProperty("responses");
        responses.EnumerateObject().Select(response => response.Name)
            .ShouldBe(["200", "400"], ignoreOrder: true);
        responses.GetProperty("400").GetProperty("content")
            .GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/ProblemDetails");
        var successSchema = responses.GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema");
        successSchema.GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibraryRecommendationsResponseDto");

        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var envelope = schemas.GetProperty("OutsideLibraryRecommendationsResponseDto");
        envelope.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["items", "page", "pageSize", "totalCount", "facets"], ignoreOrder: true);
        var envelopeProperties = envelope.GetProperty("properties");
        envelopeProperties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["items", "page", "pageSize", "totalCount", "facets"], ignoreOrder: true);
        envelopeProperties.GetProperty("items").GetProperty("type").GetString().ShouldBe("array");
        envelopeProperties.GetProperty("items").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibraryRecommendationResponseDto");
        envelopeProperties.GetProperty("facets").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibraryFacetsResponseDto");
        foreach (var name in new[] { "page", "pageSize", "totalCount" })
        {
            envelopeProperties.GetProperty(name).GetProperty("format").GetString().ShouldBe("int32");
        }

        var dto = schemas.GetProperty("OutsideLibraryRecommendationResponseDto");
        dto.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["tmdbId", "title", "releaseYear", "posterPath", "reason", "seeds"], ignoreOrder: true);
        var properties = dto.GetProperty("properties");
        properties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["tmdbId", "title", "releaseYear", "posterPath", "reason", "seeds"], ignoreOrder: true);
        properties.GetProperty("title").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("reason").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("posterPath").GetProperty("type").EnumerateArray()
            .Select(item => item.GetString()).ShouldBe(["null", "string"], ignoreOrder: true);
        properties.GetProperty("releaseYear").GetProperty("type").EnumerateArray()
            .Select(item => item.GetString()).ShouldContain("null");
        properties.GetProperty("tmdbId").GetProperty("format").GetString().ShouldBe("int32");
        properties.GetProperty("seeds").GetProperty("type").GetString().ShouldBe("array");
        properties.GetProperty("seeds").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibrarySeedResponseDto");

        var seedDto = schemas.GetProperty("OutsideLibrarySeedResponseDto");
        seedDto.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["key", "title"], ignoreOrder: true);
        seedDto.GetProperty("properties").GetProperty("key").GetProperty("type").GetString().ShouldBe("string");
        seedDto.GetProperty("properties").GetProperty("title").GetProperty("type").GetString().ShouldBe("string");

        var facets = schemas.GetProperty("OutsideLibraryFacetsResponseDto");
        facets.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["seeds", "decades"], ignoreOrder: true);
        var facetProperties = facets.GetProperty("properties");
        facetProperties.GetProperty("seeds").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibrarySeedFacetResponseDto");
        facetProperties.GetProperty("decades").GetProperty("items").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/OutsideLibraryDecadeFacetResponseDto");

        var seedFacet = schemas.GetProperty("OutsideLibrarySeedFacetResponseDto");
        seedFacet.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["key", "title", "count"], ignoreOrder: true);
        seedFacet.GetProperty("properties").GetProperty("count").GetProperty("format").GetString().ShouldBe("int32");

        var decadeFacet = schemas.GetProperty("OutsideLibraryDecadeFacetResponseDto");
        decadeFacet.GetProperty("required").EnumerateArray().Select(property => property.GetString())
            .ShouldBe(["decade", "count"], ignoreOrder: true);
        decadeFacet.GetProperty("properties").GetProperty("decade").GetProperty("format").GetString().ShouldBe("int32");
        decadeFacet.GetProperty("properties").GetProperty("count").GetProperty("format").GetString().ShouldBe("int32");

        var choice = paths.GetProperty("/api/recommendations/not-in-library/{tmdbId}/choice");
        choice.GetProperty("put").GetProperty("operationId").GetString().ShouldBe("RecordOutsideLibraryChoice");
        choice.GetProperty("put").GetProperty("responses").EnumerateObject().Select(response => response.Name)
            .ShouldBe(["204", "400", "422"], ignoreOrder: true);
        choice.GetProperty("delete").GetProperty("operationId").GetString().ShouldBe("RemoveOutsideLibraryChoice");
        choice.GetProperty("delete").GetProperty("responses").EnumerateObject().Select(response => response.Name)
            .ShouldBe(["204", "400", "422"], ignoreOrder: true);
    }

    [Fact]
    public async Task Scalar_DevelopmentHost_ServesTheReferenceUiWiredToTheDocument()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        using var response = await client.GetAsync(ScalarRoute, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var contentType = response.Content.Headers.ContentType;
        contentType.ShouldNotBeNull();
        contentType.MediaType.ShouldBe(HtmlMediaType);
        body.ShouldContain(ScalarTitle);
        body.ShouldContain(ScalarDocumentReference);
    }

    [Theory]
    [MemberData(nameof(DocumentationRoutes))]
    public async Task DocumentationRoute_ProductionHost_ReturnsNotFound(string route)
    {
        // arrange
        await using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment(Environments.Production));
        using var client = production.CreateClient();

        // act
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        production.Services.GetRequiredService<IOptions<FeatureOptions>>().Value.LocalPlay.ShouldBeFalse();
    }

    [Fact]
    public async Task Export_DevelopmentHost_GeneratesTheSharedDocumentAndResolvesTheCheckoutPaths()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();
        var root = RepositoryRoot();
        var baseline = CommittedBaselinePath;
        var snapshot = DerivedSnapshotPath;

        // act
        var document = await GenerateDocumentAsync(client);

        // assert
        client.BaseAddress.ShouldBe(new Uri("http://localhost/"));
        document.ShouldNotBeNullOrWhiteSpace();
        File.Exists(Path.Combine(root, RootMarkerFileName)).ShouldBeTrue();
        IsWithinRoot(baseline, root).ShouldBeTrue();
        IsWithinRoot(snapshot, root).ShouldBeTrue();
    }

    [Fact]
    public async Task DriftMatchesCommittedBaseline()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = NormalizeLineEndings(await GenerateDocumentAsync(client));

        // assert
        File.Exists(CommittedBaselinePath).ShouldBeTrue($"Missing committed baseline '{CommittedBaselineRelativePath}'.");
        File.Exists(DerivedSnapshotPath).ShouldBeTrue($"Missing derived snapshot '{DerivedSnapshotRelativePath}'.");
        NormalizeLineEndings(await File.ReadAllTextAsync(CommittedBaselinePath, TestContext.Current.CancellationToken)).ShouldBe(document);
        NormalizeLineEndings(await File.ReadAllTextAsync(DerivedSnapshotPath, TestContext.Current.CancellationToken)).ShouldBe(document);

        await Verifier.Verify(target: document, extension: "json")
            .UseDirectory(SnapshotDirectory)
            .UseFileName(SnapshotFileName);
    }

    [Fact]
    public async Task Document_RepeatedGeneration_IsIdenticalAfterNormalization()
    {
        // arrange
        await using var firstHost = CreateDevelopmentHost();
        await using var secondHost = CreateDevelopmentHost();
        using var firstClient = firstHost.CreateClient();
        using var secondClient = secondHost.CreateClient();

        // act
        var firstDocument = NormalizeLineEndings(await GenerateDocumentAsync(firstClient));
        var secondDocument = NormalizeLineEndings(await GenerateDocumentAsync(secondClient));

        // assert
        firstDocument.ShouldNotBeNullOrWhiteSpace();
        secondDocument.ShouldBe(firstDocument);
    }

    [Fact]
    public async Task ProblemDetailsSchema_DocumentsOptionalReasonAndTraceIdStrings()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var problem = schemas.GetProperty("ProblemDetails");
        var properties = problem.GetProperty("properties");
        foreach (var name in new[] { "reason", "traceId" })
        {
            properties.TryGetProperty(name, out var property).ShouldBeTrue($"ProblemDetails must document {name}.");
            property.GetProperty("type").GetString().ShouldBe("string");
            if (problem.TryGetProperty("required", out var required))
            {
                required.EnumerateArray().Select(item => item.GetString()).ShouldNotContain(name);
            }
        }
    }

    [Fact]
    public async Task Document_OutsideLibraryChoice_DocumentsTheExactWireSetAndResponses()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var paths = parsed.RootElement.GetProperty("paths");
        var put = paths
            .GetProperty("/api/recommendations/not-in-library/{tmdbId}/choice")
            .GetProperty("put");
        put.GetProperty("operationId").GetString().ShouldBe("RecordOutsideLibraryChoice");
        var bodySchema = put
            .GetProperty("requestBody")
            .GetProperty("content")
            .GetProperty("application/json")
            .GetProperty("schema");
        var bodyReference = bodySchema.TryGetProperty("$ref", out var directReference)
            ? directReference.GetString()
            : bodySchema.GetProperty("oneOf").EnumerateArray()
                .Where(item => item.TryGetProperty("$ref", out _))
                .Select(item => item.GetProperty("$ref").GetString())
                .Single();
        bodyReference.ShouldBe("#/components/schemas/SetOutsideLibraryChoiceRequest");
        var choiceRequest = parsed.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("SetOutsideLibraryChoiceRequest");
        choiceRequest.GetProperty("required").EnumerateArray()
            .Select(item => item.GetString()).ShouldBe(["choice"]);
        var choice = choiceRequest.GetProperty("properties").GetProperty("choice");
        choice.GetProperty("type").GetString().ShouldBe("string");
        choice.GetProperty("enum").EnumerateArray()
            .Select(item => item.GetString()).ShouldBe(["liked", "watched", "notInterested"]);
        put.GetProperty("responses").EnumerateObject().Select(item => item.Name)
            .ShouldBe(["204", "400", "422"], ignoreOrder: true);
        var delete = paths
            .GetProperty("/api/recommendations/not-in-library/{tmdbId}/choice")
            .GetProperty("delete");
        delete.GetProperty("operationId").GetString().ShouldBe("RemoveOutsideLibraryChoice");
        delete.GetProperty("responses").EnumerateObject().Select(item => item.Name)
            .ShouldBe(["204", "400", "422"], ignoreOrder: true);
    }

    [Fact]
    public async Task Document_StatusContract_UsesStringEnumsAndQ2Fields()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var paths = parsed.RootElement.GetProperty("paths");
        paths.GetProperty("/api/status").GetProperty("get").GetProperty("operationId").GetString()
            .ShouldBe("GetStatus");
        paths.GetProperty("/api/status/live").GetProperty("post").GetProperty("operationId").GetString()
            .ShouldBe("RunLiveStatusChecks");
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        schemas.GetProperty("StatusState").GetProperty("enum").EnumerateArray()
            .Select(item => item.GetString()).ShouldBe(["ok", "warning", "failing", "off"]);
        schemas.GetProperty("StatusKind").GetProperty("enum").EnumerateArray()
            .Select(item => item.GetString()).ShouldBe(["cheap", "live"]);
        var check = schemas.GetProperty("StatusCheck");
        check.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["name", "kind", "state", "summary", "fix"], ignoreOrder: true);
        check.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["name", "kind", "state", "summary", "fix", "lastResultAt"], ignoreOrder: true);
        var response = schemas.GetProperty("StatusResponse");
        response.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["checks", "checkedAt", "version", "commit", "keySet"], ignoreOrder: true);
    }

    [Fact]
    public async Task ProblemDetailsSchema_DocumentsOptionalSettledSearchProviderOutcomes()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        var problem = schemas.GetProperty("ProblemDetails");
        var providers = problem.GetProperty("properties").GetProperty("providers");
        providers.GetProperty("type").GetString().ShouldBe("array");
        var outcome = providers.GetProperty("items");
        outcome.GetProperty("type").GetString().ShouldBe("object");
        outcome.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["providerId", "state", "reason", "quota"], ignoreOrder: true);
        if (problem.TryGetProperty("required", out var required))
        {
            required.EnumerateArray().Select(item => item.GetString()).ShouldNotContain("providers");
        }
    }

    [Fact]
    public async Task ProblemDetailsSchema_LeavesUnrelatedSchemasUntouched()
    {
        // arrange
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();

        // act
        var document = await GenerateDocumentAsync(client);
        using var parsed = JsonDocument.Parse(document);

        // assert
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        schemas.TryGetProperty("HttpValidationProblemDetails", out _).ShouldBeFalse();
        var unrelated = schemas.GetProperty("EnrichmentStatusChangedDto").GetProperty("properties");
        unrelated.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["id", "enrichmentStatus"], ignoreOrder: true);
        var summary = schemas.GetProperty("MovieSummaryResponse").GetProperty("properties");
        summary.TryGetProperty("reason", out _).ShouldBeFalse();
        summary.TryGetProperty("traceId", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task OpenApiRegeneration_OptInEnabled_WritesTheBaselineAndDerivedSnapshotTogether()
    {
        // arrange
        Assert.SkipUnless(RegenerationEnabled, RegenerationSkipReason);
        await using var development = CreateDevelopmentHost();
        using var client = development.CreateClient();
        var root = RepositoryRoot();
        var baseline = CommittedBaselinePath;
        var snapshot = DerivedSnapshotPath;
        IsWithinRoot(baseline, root).ShouldBeTrue();
        IsWithinRoot(snapshot, root).ShouldBeTrue();
        var document = NormalizeLineEndings(await GenerateDocumentAsync(client));

        // act
        WriteRegeneratedOutput(baseline, document);
        WriteRegeneratedOutput(snapshot, document);

        // assert
        client.BaseAddress.ShouldBe(new Uri("http://localhost/"));
        File.Exists(baseline).ShouldBeTrue();
        File.Exists(snapshot).ShouldBeTrue();
        NormalizeLineEndings(await File.ReadAllTextAsync(baseline, TestContext.Current.CancellationToken)).ShouldBe(document);
        NormalizeLineEndings(await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken)).ShouldBe(document);
    }

    private static bool RegenerationEnabled =>
        string.Equals(
            Environment.GetEnvironmentVariable(RegenerationSwitchName),
            RegenerationSwitchValue,
            StringComparison.OrdinalIgnoreCase);

    private static void WriteRegeneratedOutput(string path, string contents)
    {
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            throw new InvalidOperationException($"Regeneration path '{path}' has no directory.");
        }

        Directory.CreateDirectory(directory);
        File.WriteAllText(path, contents);
    }

    private WebApplicationFactory<Program> CreateDevelopmentHost() =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment(Environments.Development));

    private static async Task<string> GenerateDocumentAsync(HttpClient client)
    {
        using var response = await client.GetAsync(DocumentRoute, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return body;
    }

    private static string NormalizeLineEndings(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string RepositoryRoot()
    {
        var matches = new List<string>();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        for (var depth = 0; directory is not null && depth <= RootWalkLimit; depth++)
        {
            if (File.Exists(Path.Combine(directory.FullName, RootMarkerFileName)))
            {
                matches.Add(directory.FullName);
            }

            directory = directory.Parent;
        }

        if (matches.Count == 1)
        {
            return matches[0];
        }

        throw new InvalidOperationException(
            matches.Count == 0
                ? $"Checkout marker '{RootMarkerFileName}' was not found within {RootWalkLimit} ancestors of '{AppContext.BaseDirectory}'."
                : $"Checkout marker '{RootMarkerFileName}' is ambiguous under '{AppContext.BaseDirectory}': {string.Join(", ", matches)}.");
    }

    private static string CommittedBaselinePath =>
        Path.GetFullPath(Path.Combine(RepositoryRoot(), CommittedBaselineRelativePath));

    private static string DerivedSnapshotPath =>
        Path.GetFullPath(Path.Combine(RepositoryRoot(), DerivedSnapshotRelativePath));

    private static bool IsWithinRoot(string candidate, string root) =>
        candidate.Length > root.Length
        && candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static IEnumerable<(JsonElement Operation, string Label)> OperationEntries(JsonElement document)
    {
        foreach (var path in document.GetProperty("paths").EnumerateObject())
        {
            foreach (var member in path.Value.EnumerateObject())
            {
                if (OperationMethods.Contains(member.Name, StringComparer.Ordinal))
                {
                    yield return (member.Value, $"{member.Name.ToUpperInvariant()} {path.Name}");
                }
            }
        }
    }

    private static IEnumerable<string> Operations(JsonElement document) =>
        OperationEntries(document).Select(entry => entry.Label);

    private static IEnumerable<string> OperationsWithResponses(JsonElement document) =>
        OperationEntries(document)
            .Where(entry => entry.Operation.TryGetProperty("responses", out var responses) && responses.EnumerateObject().Any())
            .Select(entry => entry.Label);

    private static IEnumerable<string> ResponseStatuses(JsonElement document) =>
        OperationEntries(document)
            .SelectMany(entry => entry.Operation.GetProperty("responses").EnumerateObject().Select(response => response.Name));

    private static IReadOnlyList<string> SchemaTypes(JsonElement schema)
    {
        var type = schema.GetProperty("type");
        return type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Select(item => item.GetString().ShouldNotBeNull()).ToList()
            : [type.GetString().ShouldNotBeNull()];
    }

    private static JsonElement ResolveSchema(JsonElement document, JsonElement schema)
    {
        if (!schema.TryGetProperty("$ref", out var reference))
        {
            return schema;
        }

        var referenceValue = reference.GetString().ShouldNotBeNull();
        const string ComponentPrefix = "#/components/schemas/";
        referenceValue.ShouldStartWith(ComponentPrefix);
        return document.GetProperty("components").GetProperty("schemas")
            .GetProperty(referenceValue[ComponentPrefix.Length..]);
    }

    private static IEnumerable<string> Schemas(JsonElement document) =>
        document.GetProperty("components").GetProperty("schemas").EnumerateObject().Select(schema => schema.Name);

    private static IEnumerable<string> PathNames(JsonElement document) =>
        document.GetProperty("paths").EnumerateObject().Select(path => path.Name);

    private static bool IsStatusCode(string value) => value.Length == 3 && value.All(char.IsAsciiDigit);

    private static bool RequiredQuery(JsonElement parameter)
    {
        parameter.GetProperty("in").GetString().ShouldBe("query");
        return parameter.TryGetProperty("required", out var required) && required.GetBoolean();
    }

    private static void OptionalQuery(JsonElement parameter)
    {
        parameter.GetProperty("in").GetString().ShouldBe("query");
        if (parameter.TryGetProperty("required", out var required))
        {
            required.GetBoolean().ShouldBeFalse();
        }
    }
}
