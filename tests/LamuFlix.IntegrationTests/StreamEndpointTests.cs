using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Playback;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(StreamEndpointCollection))]
public sealed class StreamEndpointTests(ApiHostFactory factory)
{
    private const int KnownId = 7;
    private const int UnknownId = 999;
    private const int NonpositiveId = 0;
    private const string MovieFolder = "Heat (1995)";
    private const string ProblemDetailsJson = "application/problem+json";
    private const string BinaryMediaType = "application/octet-stream";
    private const string Mp4MediaType = "video/mp4";
    private const string ContentTypeOptionsHeader = "X-Content-Type-Options";
    private const string NoSniffValue = "nosniff";
    private const string AcceptRangesHeader = "Accept-Ranges";
    private const string HlsPlaylistMediaType = "application/vnd.apple.mpegurl";
    private const string HlsInitMediaType = "video/mp4";
    private const string HlsSegmentMediaType = "video/iso.segment";
    private const string DirectPlayType = "/problems/stream-direct-play";
    private const string HlsRequiredType = "/problems/stream-hls-required";
    private const string PreparingType = "/problems/stream-preparing";
    private const string BusyType = "/problems/stream-busy";
    private const string GenerationFailedType = "/problems/stream-generation-failed";
    private const string NotFoundType = "/problems/stream-not-found";
    private const double HlsTimestampOffsetSeconds = 10;
    private const double SegmentStartToleranceSeconds = 0.05;
    private const double SegmentLengthToleranceSeconds = 0.06;
    private const double SegmentGapToleranceSeconds = 0.06;

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly IMediaLibraryScanner scanner = Substitute.For<IMediaLibraryScanner>();
    private readonly IPlaybackHistory history = Substitute.For<IPlaybackHistory>();
    private readonly IProcessStarter starter = Substitute.For<IProcessStarter>();
    private readonly IStreamConversionService conversion = Substitute.For<IStreamConversionService>();
    private readonly CaptureLog log = new();

    [Fact]
    public async Task Get_NoRange_ReturnsFullByteExactBodyWithFrozenHeadersAndNosniff()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(4096);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(payload);
        response.Content.Headers.ContentLength.ShouldBe(payload.Length);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(Mp4MediaType);
        (await AcceptRangesAsync(response)).ShouldBe("bytes");
        NoSniff(response).ShouldBe(NoSniffValue);
        response.Content.Headers.ContentDisposition.ShouldBeNull();
        response.Headers.ETag.ShouldBeNull();
        response.Content.Headers.LastModified.ShouldBeNull();
        reader.Opens.ShouldBe(1);
    }

    [Fact]
    public async Task Get_SatisfiableSingleRange_ReturnsExactSliceWithFrozenHeadersAndNosniff()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(4096);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.Range = new RangeHeaderValue(100, 199);

        // act
        var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
        body.ShouldBe(payload[100..200]);
        response.Content.Headers.ContentLength.ShouldBe(100);
        response.Content.Headers.ContentRange.ShouldNotBeNull().ToString().ShouldBe("bytes 100-199/4096");
        (await AcceptRangesAsync(response)).ShouldBe("bytes");
        NoSniff(response).ShouldBe(NoSniffValue);
        reader.Opens.ShouldBe(1);
    }

    [Fact]
    public async Task Get_OpenEndedRange_ReturnsExactSuffixSlice()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(4096);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.Range = new RangeHeaderValue(4000, null);

        // act
        var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
        body.ShouldBe(payload[4000..]);
        response.Content.Headers.ContentRange.ShouldNotBeNull().ToString().ShouldBe("bytes 4000-4095/4096");
        NoSniff(response).ShouldBe(NoSniffValue);
    }

    [Fact]
    public async Task Get_UnsatisfiableRange_Returns416WithFrozenContentRangeAndNoNosniff()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(4096);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.Range = new RangeHeaderValue(99999, null);

        // act
        var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestedRangeNotSatisfiable);
        response.Content.Headers.ContentRange.ShouldNotBeNull().ToString().ShouldBe("bytes */4096");
        NoSniff(response).ShouldBeNull();
        body.ShouldNotContain("ProblemDetails");
    }

    [Fact]
    public async Task Get_MultipleRanges_IsCharacterizedWithoutAFrozenStatusPromise()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(4096);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.TryAddWithoutValidation("Range", "bytes=0-9,20-29");

        // act
        var response = await client.SendAsync(request, ct);

        // assert
        new[]
        {
            HttpStatusCode.OK,
            HttpStatusCode.PartialContent,
            HttpStatusCode.RequestedRangeNotSatisfiable,
        }.ShouldContain(response.StatusCode);
    }

    [Fact]
    public async Task Get_MalformedRange_IsCharacterizedWithoutAFrozenStatusPromise()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(512);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.TryAddWithoutValidation("Range", "bytes=not-a-range");

        // act
        var response = await client.SendAsync(request, ct);

        // assert
        new[]
        {
            HttpStatusCode.OK,
            HttpStatusCode.PartialContent,
            HttpStatusCode.RequestedRangeNotSatisfiable,
        }.ShouldContain(response.StatusCode);
    }

    [Fact]
    public async Task Get_UnmappedFormat_FallsBackToOctetStreamWithoutDisposition()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(64);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("zzz"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(payload);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(BinaryMediaType);
        response.Content.Headers.ContentDisposition.ShouldBeNull();
    }

    [Fact]
    public async Task Get_MappedFormat_UsesTheProviderMappingNotTheStoredFormat()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(64);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("avi"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(Mp4MediaType);
    }

    [Fact]
    public async Task Get_NonpositiveId_ReturnsBadRequestWithoutResolvingOrOpening()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var reader = new RecordingReader("/unused/file.mp4");
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(NonpositiveId), ct);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        problem.GetProperty("status").GetInt32().ShouldBe(400);
        reader.FolderAuthorizations.ShouldBeEmpty();
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public async Task Get_UnknownMovie_ReturnsNotFoundWithoutResolvingOrOpening()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var reader = new RecordingReader("/unused/file.mp4");
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(UnknownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        body.ShouldNotContain(nameof(NotFoundException));
        reader.FolderAuthorizations.ShouldBeEmpty();
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public async Task Get_MissingPrimaryFile_ReturnsNotFoundWithoutServingBytes()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader("/unused/file.mp4") { OpenFailure = new NotFoundException() };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        body.ShouldNotContain(nameof(NotFoundException));
        reader.Opens.ShouldBe(1);
    }

    [Fact]
    public async Task Get_NoEligiblePrimaryVideo_ReturnsConflictProblem()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Throws(new InvalidTransitionException("Library folder 'x' contains no eligible top-level video file."));
        var reader = new RecordingReader("/unused/file.mp4");
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        problem.GetProperty("status").GetInt32().ShouldBe(409);
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public async Task Get_ContainmentDenial_ReturnsSanitizedForbiddenFromThePolicyExceptionOnly()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        var reader = new RecordingReader("/unused/file.mp4")
        {
            FolderFailure = new LibraryFileAccessDeniedException($"'{MovieFolder}' is outside the authorized library root."),
        };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var problem = JsonDocument.Parse(body).RootElement.Clone();

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        problem.GetProperty("status").GetInt32().ShouldBe(403);
        problem.GetProperty("title").GetString().ShouldBe("Forbidden");
        body.ShouldNotContain(MovieFolder);
        body.ShouldNotContain("authorized library root");
        body.ShouldNotContain(nameof(LibraryFileAccessDeniedException));
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public async Task Get_UnexpectedFilesystemAccessDenial_ReturnsSanitizedInternalServerError()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader("/unused/file.mp4") { OpenFailure = new UnauthorizedAccessException("C:/library/x") };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        body.ShouldNotContain("C:/library");
        body.ShouldNotContain(nameof(UnauthorizedAccessException));
    }

    [Fact]
    public async Task Get_OperationalIoFault_ReturnsSanitizedInternalServerErrorNotNullServedBytes()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader("/unused/file.mp4") { OpenFailure = new IOException("device not ready at C:/library/x") };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        body.ShouldNotContain("device not ready");
    }

    [Fact]
    public async Task Get_AuthorizeFolder_RunsBeforeResolveAndOpensExactlyOnceAfterResolve()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(256);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        reader.Sequence.ShouldBe(["authorize-folder", "open"]);
        reader.FolderAuthorizations.ShouldBe([MovieFolder]);
        reader.OpenedPaths.ShouldBe([ResolvedPath("mp4")]);
        reader.Opens.ShouldBe(1);
    }

    [Fact]
    public async Task Get_DeniedFolder_PreventsResolverInvocationAndOpen()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        var reader = new RecordingReader("/unused/file.mp4") { FolderFailure = new LibraryFileAccessDeniedException() };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        scanner.DidNotReceive().ResolvePrimaryVideo(Arg.Any<LibraryPath>());
        reader.Opens.ShouldBe(0);
        reader.Sequence.ShouldBe(["authorize-folder"]);
    }

    [Fact]
    public async Task Get_LocalPlayDisabled_StreamsWithZeroHistoryOrProcessSideEffects()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(128);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(payload);
        host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<FeatureOptions>>()
            .Value.LocalPlay.ShouldBeFalse();
        starter.DidNotReceive().Start(Arg.Any<ProcessStartInfo>());
        await history.DidNotReceive().RecordAsync(Arg.Any<PlaybackEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_SuccessfulStream_TransfersOwnershipSoTheOpenedStreamIsDisposed()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(64);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        reader.OpenedStreams.ShouldHaveSingleItem().Disposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Get_ContainmentDenial_LogsTheRequestedMovieIdWithoutFilesystemPaths()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        var reader = new RecordingReader("/unused/file.mp4")
        {
            FolderFailure = new LibraryFileAccessDeniedException($"'{MovieFolder}' escapes the root."),
        };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var entry = log.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Warning);
        entry.State.ShouldContain(pair => pair.Key == "MovieId" && Equals(pair.Value, KnownId));
        entry.Message.ShouldNotContain(MovieFolder);
    }

    [Fact]
    public async Task Get_MappedPreHeaderError_LogsTheRequestedMovieIdWithoutFilesystemPaths()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader("/unused/file.mp4") { OpenFailure = new NotFoundException() };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var entry = log.Entries.ShouldHaveSingleItem();
        entry.State.ShouldContain(pair => pair.Key == "MovieId" && Equals(pair.Value, KnownId));
        entry.Message.ShouldNotContain(MovieFolder);
        entry.Message.ShouldNotContain("/unused/file.mp4");
    }

    [Fact]
    public async Task Get_MidBodyReadFailure_DoesNotEmitSecondJsonBody()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader("/unused/file.mp4")
        {
            StreamFactory = () => new FailingStream(Payload(1024), failAfterBytes: 128, new IOException("mid-body fault")),
        };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        using var response = await client.GetAsync(StreamRoute(KnownId), HttpCompletionOption.ResponseHeadersRead, ct);
        var received = new List<byte>();
        var readFailure = await Record.ExceptionAsync(async () =>
        {
            await using var bodyStream = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[64];
            int read;
            while ((read = await bodyStream.ReadAsync(buffer, ct)) > 0)
            {
                received.AddRange(buffer[..read]);
            }
        });

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldNotBe(ProblemDetailsJson);
        readFailure.ShouldNotBeNull();
        received.Count.ShouldBeLessThanOrEqualTo(128);
        received.Count.ShouldBeLessThan(1024);
        System.Text.Encoding.UTF8.GetString([.. received]).ShouldNotContain("ProblemDetails");
        var failure = log.Entries.ShouldHaveSingleItem();
        failure.State.ShouldContain(pair => pair.Key == "MovieId" && Equals(pair.Value, KnownId));
        failure.Message.ShouldNotContain("mid-body fault");
    }

    [Fact]
    public async Task Get_MissingFolder_ReturnsSanitizedNotFoundProblem()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Throws(new NotFoundException());
        var reader = new RecordingReader("/unused/file.mp4");
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        body.ShouldNotContain(MovieFolder);
        body.ShouldNotContain(nameof(NotFoundException));
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public void Routes_StreamEndpoint_MirrorsTheLibraryCallerAccessPolicy()
    {
        // arrange
        using var host = new ApiHostFactory();
        var endpoints = host.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .ToArray();

        // act
        var stream = endpoints.First(endpoint => RouteOf(endpoint) == "/api/movies/{id:int}/stream");
        var library = endpoints.First(endpoint =>
            RouteOf(endpoint) == "/api/movies/{id:int}" && IsGet(endpoint));

        // assert
        AuthorizeMetadata(stream).ShouldBe(AuthorizeMetadata(library));
        AllowAnonymousMetadata(stream).ShouldBe(AllowAnonymousMetadata(library));
    }

    [Fact]
    public async Task Get_IfRangeWithoutValidators_IsCharacterizedWithoutAConditionalContract()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(2048);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, StreamRoute(KnownId));
        request.Headers.Range = new RangeHeaderValue(0, 99);
        request.Headers.TryAddWithoutValidation("If-Range", "\"some-validator\"");

        // act
        var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        new[] { HttpStatusCode.OK, HttpStatusCode.PartialContent }.ShouldContain(response.StatusCode);
        response.StatusCode.ShouldNotBe(HttpStatusCode.NotModified);
        body.Length.ShouldBe(
            response.StatusCode == HttpStatusCode.OK ? payload.Length : 100);
    }

    [Fact]
    public async Task Get_ClientCancellationAfterHeaders_DisposesTheStreamWithoutASecondResponse()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var payload = Payload(8192);
        using var library = new TemporaryLibraryFile(payload);
        DetailsReturning(KnownDetails("mp4"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mp4"));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();
        using var abort = new CancellationTokenSource();

        // act
        using var response = await client.GetAsync(
            StreamRoute(KnownId), HttpCompletionOption.ResponseHeadersRead, ct);
        await abort.CancelAsync();
        var cancelled = await Record.ExceptionAsync(async () =>
        {
            await using var bodyStream = await response.Content.ReadAsStreamAsync(CancellationToken.None);
            await bodyStream.CopyToAsync(Stream.Null, abort.Token);
        });

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        _ = cancelled;
        reader.OpenedStreams.ShouldHaveSingleItem().Disposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Ac13_RealFfmpeg_Ac3FixtureDeliversPlaylistInitSegmentsAndCatalogProblems()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-cues-30s.mkv");
        using var scratch = new TemporaryHlsScratch();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        var reader = new RecordingReader(library.Path);
        await using var host = CreateRealHlsHost(scratch.Path, reader);
        using var client = host.CreateClient();

        // act
        var playlist = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var playlistBody = await playlist.Content.ReadAsStringAsync(ct);
        var first = await client.GetAsync(HlsSegmentRoute(KnownId, 0), ct);
        var firstBytes = await first.Content.ReadAsByteArrayAsync(ct);
        var reused = await client.GetAsync(HlsSegmentRoute(KnownId, 12), ct);
        var reusedBytes = await reused.Content.ReadAsByteArrayAsync(ct);
        var init = await client.GetAsync(HlsInitRoute(KnownId), ct);
        var initBytes = await init.Content.ReadAsByteArrayAsync(ct);
        var outside = await client.GetAsync(HlsSegmentRoute(KnownId, 15), ct);
        var outsideBody = await outside.Content.ReadAsStringAsync(ct);
        var stream = await client.GetAsync(StreamRoute(KnownId), ct);
        var streamBody = await stream.Content.ReadAsStringAsync(ct);

        // assert
        playlist.StatusCode.ShouldBe(HttpStatusCode.OK);
        playlist.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsPlaylistMediaType);
        playlistBody.ShouldContain("#EXTM3U");
        playlistBody.ShouldContain("#EXT-X-PLAYLIST-TYPE:VOD");
        playlistBody.ShouldContain("#EXT-X-ENDLIST");
        (playlistBody.Split("#EXTINF").Length - 1).ShouldBeGreaterThanOrEqualTo(8);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        first.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsSegmentMediaType);
        firstBytes.Length.ShouldBeGreaterThan(0);
        reused.StatusCode.ShouldBe(HttpStatusCode.OK);
        reused.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsSegmentMediaType);
        reusedBytes.Length.ShouldBeGreaterThan(0);
        init.StatusCode.ShouldBe(HttpStatusCode.OK);
        init.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsInitMediaType);
        initBytes.Length.ShouldBeGreaterThan(0);
        AssertStreamProblem(outside, outsideBody, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        AssertStreamProblem(stream, streamBody, HttpStatusCode.Conflict, HlsRequiredType, "HLS required");
        reader.FolderAuthorizations.Count.ShouldBe(6);
        var mediaFiles = Directory.GetFiles(Path.Combine(scratch.Path, "hls"), "*", SearchOption.AllDirectories)
            .Where(path => path.Split(Path.DirectorySeparatorChar).All(segment => !segment.StartsWith(".stage-", StringComparison.Ordinal)))
            .ToArray();
        mediaFiles.ShouldNotBeEmpty();
        mediaFiles.ShouldAllBe(path => Path.GetFileName(path) == "init.mp4"
            || (Path.GetFileName(path).StartsWith("seg-", StringComparison.Ordinal)
                && Path.GetFileName(path).EndsWith(".m4s", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Ac13_RealFfprobe_HlsAlignment_SeekFirstThenStart_SegmentsAlignWithPlaylist()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-bframes-uneven-40s.mkv");
        using var scratch = new TemporaryHlsScratch();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        await using var host = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path));
        using var client = host.CreateClient();
        var runner = new SystemProcessRunner();

        // act
        var playlist = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var playlistBody = await playlist.Content.ReadAsStringAsync(ct);
        var durations = ParseExtinfDurations(playlistBody);
        var timings = new Dictionary<int, HlsSegmentTiming>();
        foreach (var segment in new[] { 5, 6, 7, 9, 0, 1, 2, 3, 4, 8, 10, 11, 12 })
        {
            timings[segment] = await FetchSegmentTimingAsync(client, runner, segment, ct);
        }

        // assert
        playlist.StatusCode.ShouldBe(HttpStatusCode.OK);
        durations.Count.ShouldBe(13);
        var expectedStarts = ExpectedStarts(durations);
        for (var segment = 0; segment < durations.Count; segment++)
        {
            var timing = timings[segment];
            AssertSegmentStart(timing, expectedStarts[segment]);
            if (segment < durations.Count - 1)
            {
                Math.Abs(timing.VideoLength - durations[segment])
                    .ShouldBeLessThanOrEqualTo(
                        SegmentLengthToleranceSeconds,
                        $"Segment {segment}: video length {timing.VideoLength} differs from EXTINF {durations[segment]}.");
            }

            if (segment > 0)
            {
                var previous = timings[segment - 1];
                Math.Abs(timing.FirstVideoPts - previous.LastVideoEnd)
                    .ShouldBeLessThan(
                        SegmentGapToleranceSeconds,
                        $"Segment {segment}: video gap {timing.FirstVideoPts - previous.LastVideoEnd} after segment {segment - 1}.");
                Math.Abs(timing.FirstAudioPts - previous.LastAudioEnd)
                    .ShouldBeLessThan(
                        SegmentGapToleranceSeconds,
                        $"Segment {segment}: audio gap {timing.FirstAudioPts - previous.LastAudioEnd} after segment {segment - 1}.");
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(12)]
    public async Task Ac13_RealFfprobe_HlsAlignment_FreshHostAtSegment_StartMatchesPlaylist(int segment)
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-bframes-uneven-40s.mkv");
        using var scratch = new TemporaryHlsScratch();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        await using var host = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path));
        using var client = host.CreateClient();
        var runner = new SystemProcessRunner();

        // act
        var playlist = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var playlistBody = await playlist.Content.ReadAsStringAsync(ct);
        var durations = ParseExtinfDurations(playlistBody);
        var timing = await FetchSegmentTimingAsync(client, runner, segment, ct);

        // assert
        playlist.StatusCode.ShouldBe(HttpStatusCode.OK);
        segment.ShouldBeLessThan(durations.Count);
        AssertSegmentStart(timing, ExpectedStarts(durations)[segment]);
    }

    private static async Task<HlsSegmentTiming> FetchSegmentTimingAsync(
        HttpClient client,
        IProcessRunner runner,
        int segment,
        CancellationToken ct)
    {
        var segmentResponse = await client.GetAsync(HlsSegmentRoute(KnownId, segment), ct);
        var segmentBytes = await segmentResponse.Content.ReadAsByteArrayAsync(ct);
        segmentResponse.StatusCode.ShouldBe(
            HttpStatusCode.OK, $"Segment {segment}: expected OK but got {segmentResponse.StatusCode}.");
        segmentBytes.Length.ShouldBeGreaterThan(0, $"Segment {segment}: empty segment body.");
        var initResponse = await client.GetAsync(HlsInitRoute(KnownId), ct);
        var initBytes = await initResponse.Content.ReadAsByteArrayAsync(ct);
        initResponse.StatusCode.ShouldBe(
            HttpStatusCode.OK, $"Segment {segment}: init expected OK but got {initResponse.StatusCode}.");
        initBytes.Length.ShouldBeGreaterThan(0, $"Segment {segment}: empty init body.");
        return await Dev575Ac13Support.ProbeSegmentAsync(runner, segment, initBytes, segmentBytes, ct);
    }

    private static void AssertSegmentStart(HlsSegmentTiming timing, double expectedStart)
    {
        var actualStart = timing.FirstVideoPts - HlsTimestampOffsetSeconds;
        Math.Abs(actualStart - expectedStart).ShouldBeLessThanOrEqualTo(
            SegmentStartToleranceSeconds,
            $"Segment {timing.Segment}: first video pts {timing.FirstVideoPts} minus offset "
            + $"{HlsTimestampOffsetSeconds} is {actualStart}, expected start {expectedStart}.");
    }

    private static List<double> ParseExtinfDurations(string playlistBody)
    {
        var durations = new List<double>();
        foreach (var line in playlistBody.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("#EXTINF:", StringComparison.Ordinal))
            {
                var value = trimmed["#EXTINF:".Length..].Split(',')[0];
                durations.Add(double.Parse(value, CultureInfo.InvariantCulture));
            }
        }

        return durations;
    }

    private static List<double> ExpectedStarts(IReadOnlyList<double> durations)
    {
        var starts = new List<double>(durations.Count);
        var start = 0.0;
        foreach (var duration in durations)
        {
            starts.Add(start);
            start += duration;
        }

        return starts;
    }

    [Fact]
    public async Task Ac13_RealFfprobe_AacFixture_PlaylistReturnsDirectPlayProblemWithoutAnFfmpegRun()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("aac-cues-30s.mkv");
        using var scratch = new TemporaryHlsScratch();
        using var runner = new HangProcessRunner();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        await using var host = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path), runner);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, HttpStatusCode.Conflict, DirectPlayType, "Direct play");
        runner.Invocations.ShouldAllBe(executable => executable == "ffprobe");
        Directory.GetFiles(Path.Combine(scratch.Path, "hls"), "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/api/movies/7/stream/hls/index.m3u8")]
    [InlineData("/api/movies/7/stream/hls/init.mp4")]
    [InlineData("/api/movies/7/stream/hls/seg-3.m4s")]
    public async Task Ac13_HiddenAndGuessedMovies_ShareNotFoundWithoutStartingAProcess(string route)
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-cues-30s.mkv");
        using var scratch = new TemporaryHlsScratch();
        using var runner = new HangProcessRunner();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        var reader = new RecordingReader(library.Path)
        {
            FolderFailure = new LibraryFileAccessDeniedException(),
        };
        await using var host = CreateRealHlsHost(scratch.Path, reader, runner);
        using var client = host.CreateClient();
        var sidecar = Path.Combine(scratch.Path, "hls-sidecars", "guessed.json");
        // ReSharper disable once NullableWarningSuppressionIsUsed
        Directory.CreateDirectory(Path.GetDirectoryName(sidecar)!);
        await File.WriteAllBytesAsync(sidecar, new byte[] { 9, 9, 9 }, ct);
        var temporary = Path.Combine(scratch.Path, "hls", "init.mp4.tmp");
        // ReSharper disable once NullableWarningSuppressionIsUsed
        Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);
        await File.WriteAllBytesAsync(temporary, [8, 8, 8], ct);

        // act
        var hidden = await client.GetAsync(route, ct);
        var hiddenBody = await hidden.Content.ReadAsStringAsync(ct);
        var guessed = await client.GetAsync(
            route.Replace("/movies/7/", "/movies/99999/", StringComparison.Ordinal), ct);
        var guessedBody = await guessed.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(hidden, hiddenBody, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        AssertStreamProblem(guessed, guessedBody, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        JsonDocument.Parse(hiddenBody).RootElement.GetProperty("traceId").GetString()
            .ShouldNotBeNullOrWhiteSpace();
        JsonDocument.Parse(guessedBody).RootElement.GetProperty("traceId").GetString()
            .ShouldNotBeNullOrWhiteSpace();
        runner.Invocations.ShouldBeEmpty();
        (await File.ReadAllBytesAsync(sidecar, ct)).ShouldBe(new byte[] { 9, 9, 9 });
        (await File.ReadAllBytesAsync(temporary, ct)).ShouldBe(new byte[] { 8, 8, 8 });
        reader.FolderAuthorizations.ShouldHaveSingleItem().ShouldBe(MovieFolder);
    }

    [Fact]
    public async Task Ac13_ForcedHang_SilenceStopsRealChildAndIdleWipesOldWriterOutput()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-cues-30s.mkv");
        using var scratch = new TemporaryHlsScratch();
        using var runner = new HangProcessRunner();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        await using var host = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path), runner, clock);
        using var client = host.CreateClient();
        using var requestAbort = new CancellationTokenSource();

        // act
        var pending = client.GetAsync(HlsSegmentRoute(KnownId, 5), requestAbort.Token);
        var identity = await runner.Started.WaitAsync(TimeSpan.FromSeconds(30), ct);
        identity.IsAlive.ShouldBeTrue();
        await requestAbort.CancelAsync();
        _ = await Record.ExceptionAsync(async () => await pending);
        clock.Advance(TimeSpan.FromSeconds(16));
        var service = (StreamConversionService)host.Services.GetRequiredService<IStreamConversionService>();
        await service.CleanupAsync(ct);
        await runner.Exited.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await Dev575Ac13Support.WaitForRunCompletionAsync(service, ct);

        // assert
        identity.IsAlive.ShouldBeFalse();
        Directory.GetFiles(Path.Combine(scratch.Path, "hls"), "*.part", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.GetDirectories(Path.Combine(scratch.Path, "hls")).ShouldNotBeEmpty();
        var sidecar = Path.Combine(scratch.Path, "hls-sidecars", "kept.json");
        File.WriteAllBytes(sidecar, [4, 2]);
        clock.Advance(TimeSpan.FromMinutes(61));
        await service.CleanupAsync(ct);

        // assert: media tree gone, sidecar excluded by path
        Directory.GetFiles(Path.Combine(scratch.Path, "hls"), "*", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.GetDirectories(Path.Combine(scratch.Path, "hls"))
            .SelectMany(version => Directory.GetDirectories(version)).ShouldBeEmpty();
        (await File.ReadAllBytesAsync(sidecar, ct)).ShouldBe(new byte[] { 4, 2 });

        // act/assert: a restarted writer cannot serve the old writer output
        Directory.CreateDirectory(Path.Combine(scratch.Path, "hls", "old-writer", "1"));
        await File.WriteAllBytesAsync(
            Path.Combine(scratch.Path, "hls", "old-writer", "1", "seg-99.m4s"), [7, 7, 7], ct);
        await using var restarted = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path), runner, clock);
        using var restartedClient = restarted.CreateClient();
        var replay = await restartedClient.GetAsync(HlsSegmentRoute(KnownId, 99), ct);
        var replayBody = await replay.Content.ReadAsStringAsync(ct);
        AssertStreamProblem(replay, replayBody, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        File.Exists(Path.Combine(scratch.Path, "hls", "old-writer", "1", "seg-99.m4s")).ShouldBeFalse();
        (await File.ReadAllBytesAsync(sidecar, ct)).ShouldBe(new byte[] { 4, 2 });
    }

    [Fact]
    public async Task Ac13_SourceVersionChange_RevalidatesHashThroughTheHttpSurface()
    {
        // arrange
        await Dev575Ac13Support.EnsureToolsAvailableAsync();
        var ct = TestContext.Current.CancellationToken;
        using var library = new Ac13LibraryFile("ac3-cues-30s.mkv");
        using var scratch = new TemporaryHlsScratch();
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>())
            .Returns(new PrimaryVideo(new LibraryPath(library.Path), new MediaFormat("mkv")));
        await using var host = CreateRealHlsHost(scratch.Path, new RecordingReader(library.Path));
        using var client = host.CreateClient();
        var mediaRoot = Path.Combine(scratch.Path, "hls");

        // act
        (await client.GetAsync(HlsSegmentRoute(KnownId, 0), ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var first = Directory.GetDirectories(mediaRoot).Single();
        await using (var append = new FileStream(library.Path, FileMode.Append, FileAccess.Write))
        {
            append.WriteByte(42);
        }

        File.SetLastWriteTimeUtc(library.Path, TimeProvider.System.GetUtcNow().UtcDateTime);
        (await client.GetAsync(HlsSegmentRoute(KnownId, 0), ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // assert
        var versions = Directory.GetDirectories(mediaRoot);
        versions.Length.ShouldBe(2);
        versions.ShouldContain(first);
        versions.Count(path => path != first).ShouldBe(1);
        versions.ShouldAllBe(path => Path.GetFileName(path).Length == 64);
        Directory.GetFiles(mediaRoot, "*.tmp", SearchOption.AllDirectories)
            .Where(path => path.Split(Path.DirectorySeparatorChar).All(segment => !segment.StartsWith(".stage-", StringComparison.Ordinal)))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_ConversionCodec_Returns409HlsRequiredWithoutStartingWholeFileConversion()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(256));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        PlaylistReturning();
        conversion.NeedsHlsAsync(KnownId, ResolvedPath("mkv"), Arg.Any<CancellationToken>()).Returns(true);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(StreamRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, HttpStatusCode.Conflict, HlsRequiredType, "HLS required");
        reader.Opens.ShouldBe(0);
    }

    private static string RouteOf(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText ?? string.Empty;

    private static bool IsGet(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        endpoint.Metadata
            .GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()?
            .HttpMethods.Contains("GET", StringComparer.Ordinal) == true;

    private static string[] AuthorizeMetadata(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        [.. endpoint.Metadata
            .GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
            .Select(data => $"{data.Policy}|{data.Roles}|{data.AuthenticationSchemes}")];

    private static bool AllowAnonymousMetadata(Microsoft.AspNetCore.Routing.RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null;

    [Fact]
    public async Task Document_StreamOperation_DocumentsBinary200And206AndExplicit416()
    {
        // arrange
        await using var development = factory.WithWebHostBuilder(
            builder => builder.UseEnvironment(Environments.Development));
        using var client = development.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        // act
        using var documentResponse = await client.GetAsync("/openapi/v1.json", ct);
        var document = await documentResponse.Content.ReadAsStringAsync(ct);
        using var parsed = JsonDocument.Parse(document);
        var operation = parsed.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/stream")
            .GetProperty("get");

        // assert
        documentResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        operation.GetProperty("operationId").GetString().ShouldBe("StreamMovie");
        operation.GetProperty("summary").GetString().ShouldNotBeNullOrWhiteSpace();
        var responses = operation.GetProperty("responses");
        foreach (var status in new[] { "200", "206" })
        {
            responses.GetProperty(status).GetProperty("content")
                .EnumerateObject().Select(content => content.Name)
                .ShouldBe([BinaryMediaType]);
            var schema = ResolveStreamSchema(parsed.RootElement, responses.GetProperty(status)
                .GetProperty("content")
                .GetProperty(BinaryMediaType)
                .GetProperty("schema"));
            schema.GetProperty("type").GetString().ShouldBe("string");
            schema.GetProperty("format").GetString().ShouldBe("binary");
        }

        responses.TryGetProperty("416", out _).ShouldBeTrue();
        foreach (var status in new[] { "400", "403", "404", "409", "500" })
        {
            var problemSchema = responses.GetProperty(status).GetProperty("content")
                .GetProperty(ProblemDetailsJson).GetProperty("schema");
            problemSchema.GetProperty("$ref").GetString().ShouldBe("#/components/schemas/ProblemDetails");
        }
    }

    private static JsonElement ResolveStreamSchema(JsonElement document, JsonElement schema)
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

    [Fact]
    public async Task Get_HlsPlaylist_PreparedIndex_ReturnsCompletePlaylistAsText()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        var playlist = "#EXTM3U\n#EXT-X-PLAYLIST-TYPE:VOD\n#EXT-X-ENDLIST\n";
        PlaylistReturning(playlist);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsPlaylistMediaType);
        body.ShouldBe(playlist);
        reader.FolderAuthorizations.ShouldHaveSingleItem().ShouldBe(MovieFolder);
        reader.Opens.ShouldBe(0);
        await conversion.Received(1).GetHlsPlaylistAsync(KnownId, ResolvedPath("mkv"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_HlsInit_AuthorizedSource_ReturnsFinalInitBytesWithSelectedOrdinal()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        using var media = new TemporaryLibraryFile(Payload(128, 17));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        PlaylistReturning(audioOrdinal: 2);
        var mediaPath = media.Path;
        conversion.OpenHlsMediaAsync(
                Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new HlsMediaLease(new FileStream(
                mediaPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))));
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsInitRoute(KnownId), ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsInitMediaType);
        body.ShouldBe(await File.ReadAllBytesAsync(media.Path, ct));
        await conversion.Received(1).OpenHlsMediaAsync(
            KnownId, ResolvedPath("mkv"), 2, "init.mp4", -1, Arg.Any<CancellationToken>());
        reader.FolderAuthorizations.ShouldHaveSingleItem().ShouldBe(MovieFolder);
        reader.Opens.ShouldBe(0);
    }

    [Fact]
    public async Task Get_HlsSegment_ListedInPlaylist_ReturnsFinalSegmentBytes()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        using var media = new TemporaryLibraryFile(Payload(96, 31));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        PlaylistReturning();
        var mediaPath = media.Path;
        conversion.OpenHlsMediaAsync(
                Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new HlsMediaLease(new FileStream(
                mediaPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))));
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsSegmentRoute(KnownId, 1), ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(HlsSegmentMediaType);
        body.ShouldBe(await File.ReadAllBytesAsync(media.Path, ct));
        await conversion.Received(1).OpenHlsMediaAsync(
            KnownId, ResolvedPath("mkv"), 1, "seg-1.m4s", 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_HlsSegment_OutsidePlaylist_ReturnsSharedNotFoundWithoutOpeningMedia()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        PlaylistReturning(segmentCount: 2);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsSegmentRoute(KnownId, 2), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        await conversion.DidNotReceive().OpenHlsMediaAsync(
            Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/api/movies/7/stream/hls/index.m3u8")]
    [InlineData("/api/movies/7/stream/hls/init.mp4")]
    [InlineData("/api/movies/7/stream/hls/seg-0.m4s")]
    public async Task Get_HlsMedia_FolderDenied_ValidatesAuthorizationOnEveryGetAndSharesNotFound(string route)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader("/unused/file.mkv")
        {
            FolderFailure = new LibraryFileAccessDeniedException(),
        };
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(route, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, HttpStatusCode.NotFound, NotFoundType, "Stream not found");
        reader.FolderAuthorizations.ShouldHaveSingleItem().ShouldBe(MovieFolder);
        await conversion.DidNotReceiveWithAnyArgs().GetHlsPlaylistAsync(0, string.Empty, ct);
        await conversion.DidNotReceiveWithAnyArgs().OpenHlsMediaAsync(0, string.Empty, 0, string.Empty, 0, ct);
        log.Entries.ShouldContain(entry => entry.Level == LogLevel.Warning
            && entry.EventId.Id == 575101
            && entry.State.Any(pair => pair.Key == "MovieId" && Equals(pair.Value, KnownId)));
    }

    [Theory]
    [MemberData(nameof(HlsDiscoveryProblems))]
    public async Task Get_HlsPlaylist_NamedDiscoveryFailure_ReturnsCatalogProblem(
        Exception failure, HttpStatusCode status, string type, string title)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        conversion.GetHlsPlaylistAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(failure);
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsPlaylistRoute(KnownId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, status, type, title, status == HttpStatusCode.ServiceUnavailable);
    }

    public static TheoryData<Exception, HttpStatusCode, string, string> HlsDiscoveryProblems => new()
    {
        { new HlsDirectPlayException(), HttpStatusCode.Conflict, DirectPlayType, "Direct play" },
        { new HlsPreparingException(), HttpStatusCode.ServiceUnavailable, PreparingType, "Preparing" },
        { new HlsGenerationFailedException(), HttpStatusCode.InternalServerError, GenerationFailedType, "Stream generation failed" },
    };

    [Fact]
    public async Task Get_HlsSegment_BusyRun_Returns503WithRetryAfter()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibraryFile(Payload(64));
        DetailsReturning(KnownDetails("mkv"));
        scanner.ResolvePrimaryVideo(Arg.Any<LibraryPath>()).Returns(Resolved("mkv"));
        var reader = new RecordingReader(library.Path);
        PlaylistReturning();
        conversion.OpenHlsMediaAsync(
                Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Throws(new HlsBusyException());
        await using var host = CreateHost(reader);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(HlsSegmentRoute(KnownId, 0), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        AssertStreamProblem(response, body, HttpStatusCode.ServiceUnavailable, BusyType, "Stream busy", retryAfter: true);
    }

    private WebApplicationFactory<Program> CreateRealHlsHost(
        string scratch,
        RecordingReader reader,
        IProcessRunner? runner = null,
        TimeProvider? clock = null) =>
        new ApiHostFactory(
                retainSweeper: false,
                additionalSettings: new Dictionary<string, string?>
                {
                    [$"{StreamConversionOptions.SectionName}:{nameof(StreamConversionOptions.ScratchDirectory)}"] = scratch,
                    ["Features:LocalPlay"] = "false",
                },
                timeProvider: clock)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
                services.AddSingleton(scanner);
                services.AddSingleton<ILibraryFileReader>(reader);
                if (runner is not null)
                {
                    services.RemoveAll<IProcessRunner>();
                    services.AddSingleton(runner);
                }
            }));

    private static string StreamRoute(int id) => $"/api/movies/{id}/stream";

    private static string HlsPlaylistRoute(int id) => $"/api/movies/{id}/stream/hls/index.m3u8";

    private static string HlsInitRoute(int id) => $"/api/movies/{id}/stream/hls/init.mp4";

    private static string HlsSegmentRoute(int id, int segment) => $"/api/movies/{id}/stream/hls/seg-{segment}.m4s";

    private void PlaylistReturning(
        string content = "#EXTM3U\n#EXT-X-PLAYLIST-TYPE:VOD\n#EXT-X-ENDLIST\n",
        int audioOrdinal = 1,
        int segmentCount = 2) =>
        conversion.GetHlsPlaylistAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new HlsPlaylistResult(content, HlsPlaylistMediaType, "version", audioOrdinal, segmentCount)));

    private static void AssertStreamProblem(
        HttpResponseMessage response,
        string body,
        HttpStatusCode status,
        string type,
        string title,
        bool retryAfter = false)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        using var problem = JsonDocument.Parse(body);
        var root = problem.RootElement;
        root.GetProperty("type").GetString().ShouldBe(type);
        root.GetProperty("status").GetInt32().ShouldBe((int)status);
        root.GetProperty("title").GetString().ShouldBe(title);
        root.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        if (retryAfter)
        {
            response.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(5));
        }
    }

    private static string ResolvedPath(string extension) => $"{MovieFolder}/Heat.{extension}";

    private static MovieDetails KnownDetails(string storedFormat) =>
        new(new MovieId(KnownId), "Heat", new LibraryPath(MovieFolder), new MediaFormat(storedFormat), null, false, false, Review.None, EnrichmentStatus.Enriched);

    private static PrimaryVideo Resolved(string extension) =>
        new(new LibraryPath(ResolvedPath(extension)), new MediaFormat(extension));

    private static byte[] Payload(int length, int offset = 0) =>
        [.. Enumerable.Range(0, length).Select(index => (byte)((index + offset) % 251))];

    private static Task<string?> AcceptRangesAsync(HttpResponseMessage response) =>
        Task.FromResult(response.Headers.TryGetValues(AcceptRangesHeader, out var values) ? values.Single() : null);

    private static string? NoSniff(HttpResponseMessage response) =>
        response.Headers.TryGetValues(ContentTypeOptionsHeader, out var values) ? values.Single() : null;

    private void DetailsReturning(MovieDetails details) =>
        catalog.GetDetailsAsync(new MovieId(KnownId), Arg.Any<CancellationToken>()).Returns(details);

    private WebApplicationFactory<Program> CreateHost(RecordingReader reader) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Features:LocalPlay"] = "false",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
                services.AddSingleton(scanner);
                services.AddSingleton<ILibraryFileReader>(reader);
                services.AddSingleton(starter);
                services.AddSingleton(history);
                services.AddSingleton(conversion);
                services.AddSingleton<ILoggerProvider>(new CaptureLoggerProvider(log));
            });
        });

    private sealed class RecordingReader(string streamPath) : ILibraryFileReader
    {
        private readonly List<string> sequence = [];

        public IReadOnlyList<string> Sequence => sequence;

        public List<string> FolderAuthorizations { get; } = [];

        public List<string> OpenedPaths { get; } = [];

        public List<TrackingStream> OpenedStreams { get; } = [];

        public int Opens => OpenedPaths.Count;

        public Exception? FolderFailure { get; init; }

        public Exception? OpenFailure { get; init; }

        public Func<Stream> StreamFactory { get; init; } = () => new FileStream(
            streamPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        public void AuthorizeFolder(LibraryPath folder)
        {
            ArgumentNullException.ThrowIfNull(folder);
            sequence.Add("authorize-folder");
            FolderAuthorizations.Add(folder.Value);
            if (FolderFailure is not null)
            {
                throw FolderFailure;
            }
        }

        public Stream OpenRead(LibraryPath file)
        {
            ArgumentNullException.ThrowIfNull(file);
            sequence.Add("open");
            OpenedPaths.Add(file.Value);
            if (OpenFailure is not null)
            {
                throw OpenFailure;
            }

            var tracking = new TrackingStream(StreamFactory());
            OpenedStreams.Add(tracking);
            return tracking;
        }

        public IReadOnlyList<string> EnumerateFiles(LibraryPath folder)
        {
            ArgumentNullException.ThrowIfNull(folder);
            return [];
        }

        public string ResolveFilePath(LibraryPath file)
        {
            ArgumentNullException.ThrowIfNull(file);
            return streamPath;
        }
    }

    private sealed class TrackingStream(Stream inner) : Stream
    {
        public bool Disposed { get; private set; }

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disposed = true;
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class FailingStream(byte[] payload, int failAfterBytes, Exception failure) : Stream
    {
        private int consumed;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => payload.Length;

        public override long Position
        {
            get => consumed;
            set => consumed = (int)value;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = failAfterBytes - consumed;
            if (remaining <= 0)
            {
                throw failure;
            }

            var toCopy = Math.Min(Math.Min(count, remaining), payload.Length - consumed);
            Array.Copy(payload, consumed, buffer, offset, toCopy);
            consumed += toCopy;
            return toCopy;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            consumed = (int)offset;
            return consumed;
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class CaptureLog
    {
        private readonly ConcurrentQueue<LogRecord> entries = new();

        public IReadOnlyList<LogRecord> Entries => [.. entries];

        public void Add(LogRecord record) => entries.Enqueue(record);
    }

    private sealed record LogRecord(
        LogLevel Level,
        EventId EventId,
        IReadOnlyList<KeyValuePair<string, object?>> State,
        string Message);

    private sealed class CaptureLoggerProvider(CaptureLog log) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(log, categoryName);

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger(CaptureLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!category.EndsWith("StreamEndpoints", StringComparison.Ordinal))
            {
                return;
            }

            var pairs = new List<KeyValuePair<string, object?>>();
            if (state is IEnumerable<KeyValuePair<string, object>> structured)
            {
                pairs.AddRange(structured.Select(pair => new KeyValuePair<string, object?>(pair.Key, pair.Value)));
            }

            log.Add(new LogRecord(logLevel, eventId, pairs, formatter(state, exception)));
        }
    }

    private sealed class TemporaryLibraryFile : IDisposable
    {
        public TemporaryLibraryFile(byte[] contents)
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "lamuflix-dev456-stream-" + Guid.NewGuid().ToString("N") + ".mp4");
            File.WriteAllBytes(Path, contents);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                File.Delete(Path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }
}
