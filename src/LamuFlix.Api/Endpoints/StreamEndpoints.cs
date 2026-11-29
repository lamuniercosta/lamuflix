using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Library;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Streaming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Api.Endpoints;

internal static class StreamEndpoints
{
    private const string ContentTypeOptionsHeader = "X-Content-Type-Options";
    private const string NoSniffValue = "nosniff";
    private const string BinaryContentType = "application/octet-stream";
    private const string Mp4ContentType = "video/mp4";
    private const string HlsPlaylistContentType = "application/vnd.apple.mpegurl";
    private const string HlsSegmentContentType = "video/iso.segment";
    private const string ForbiddenTitle = "Forbidden";
    private const string ForbiddenType = "https://tools.ietf.org/html/rfc9110#section-15.5.4";
    private const string LoggerCategory = "LamuFlix.Api.Endpoints.StreamEndpoints";

    internal static RouteGroupBuilder MapStreamEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/movies/{id:int}/stream", StreamMovieAsync)
            .WithName("StreamMovie")
            .WithSummary("Stream the primary video file of a movie.")
            .Produces(StatusCodes.Status200OK, typeof(Stream), BinaryContentType)
            .Produces(StatusCodes.Status206PartialContent, typeof(Stream), BinaryContentType)
            .Produces(StatusCodes.Status416RangeNotSatisfiable)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id:int}/stream/hls/index.m3u8", HlsPlaylistAsync)
            .WithName("GetHlsPlaylist")
            .WithSummary("Get the complete VOD HLS playlist for a movie.")
            .Produces(StatusCodes.Status200OK, typeof(string), HlsPlaylistContentType)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/movies/{id:int}/stream/hls/init.mp4", HlsInitAsync)
            .WithName("GetHlsInit")
            .WithSummary("Get the canonical fMP4 init segment for an HLS movie.")
            .Produces(StatusCodes.Status200OK, typeof(Stream), Mp4ContentType)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/movies/{id:int}/stream/hls/seg-{segment:int}.m4s", HlsSegmentAsync)
            .WithName("GetHlsSegment")
            .WithSummary("Get a stream-copied fMP4 HLS segment for a movie.")
            .Produces(StatusCodes.Status200OK, typeof(Stream), HlsSegmentContentType)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return api;
    }

    private static async Task<IResult> StreamMovieAsync(
        int id,
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        IStreamConversionService conversionService,
        FileExtensionContentTypeProvider contentTypeProvider,
        ILoggerFactory loggerFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{id}' is not a valid movie identifier.");
        }

        var logger = loggerFactory.CreateLogger(LoggerCategory);

        try
        {
            var details = await handler.HandleAsync(new GetMovieDetailsQuery(movieId), cancellationToken);
            reader.AuthorizeFolder(details.Path);
            var primary = scanner.ResolvePrimaryVideo(details.Path);
            if (await conversionService.NeedsHlsAsync(movieId.Value, primary.Path.Value, cancellationToken)
                    .ConfigureAwait(false))
            {
                return StreamProblem(
                    StatusCodes.Status409Conflict,
                    StreamProblemCatalog.HlsRequiredTitle,
                    StreamProblemCatalog.HlsRequiredType);
            }

            var contentType = ResolveContentType(contentTypeProvider, primary.Format);
            var raw = reader.OpenRead(primary.Path);
            StreamReaderLease? lease = null;
            StreamDelivery? delivery = null;
            try
            {
                var prepared = await conversionService.PrepareAsync(
                    movieId.Value,
                    primary.Path.Value,
                    cancellationToken).ConfigureAwait(false);
                if (prepared.Converted)
                {
                    lease = await conversionService.OpenReadAsync(prepared, cancellationToken).ConfigureAwait(false);
                    await raw.DisposeAsync();
                    delivery = new StreamDelivery(lease.Stream, movieId.Value, logger, lease);
                    contentType = Mp4ContentType;
                }
                else
                {
                    delivery = new StreamDelivery(raw, movieId.Value, logger);
                }

                httpContext.Response.OnStarting(AddNoSniffOnBinarySuccessAsync, httpContext);
                return TypedResults.Stream(delivery, contentType, enableRangeProcessing: true);
            }
            catch
            {
                if (delivery is not null)
                {
                    await delivery.DisposeAsync();
                }
                else
                {
                    lease?.Dispose();
                    await raw.DisposeAsync();
                }

                throw;
            }
        }
        catch (LibraryFileAccessDeniedException exception)
        {
            logger.LogWarning(
                "Library file policy denied the stream request for movie {MovieId} with {Failure}.",
                movieId.Value,
                exception.GetType().Name);
            return TypedResults.Problem(
                title: ForbiddenTitle,
                type: ForbiddenType,
                statusCode: StatusCodes.Status403Forbidden);
        }
        catch (Exception exception) when (exception is NotFoundException
            or InvalidTransitionException
            or UnauthorizedAccessException
            or IOException)
        {
            logger.LogWarning(
                "The stream request for movie {MovieId} failed with {Failure} before the response started.",
                movieId.Value,
                exception.GetType().Name);
            throw;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            logger.LogError(
                exception,
                "Stream conversion for movie {MovieId} failed before the response started.",
                movieId.Value);
            throw;
        }
    }

    private static async Task<IResult> HlsPlaylistAsync(
        int id,
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        IStreamConversionService conversionService,
        ILoggerFactory loggerFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!MovieId.TryCreate(id, out var movieId))
        {
            return HlsNotFoundProblem();
        }

        var logger = loggerFactory.CreateLogger(LoggerCategory);
        try
        {
            var primary = await ResolveHlsSourceAsync(handler, reader, scanner, movieId, cancellationToken)
                .ConfigureAwait(false);
            var playlist = await conversionService
                .GetHlsPlaylistAsync(movieId.Value, primary.Path.Value, cancellationToken)
                .ConfigureAwait(false);
            StreamEndpointLog.Served(
                logger, movieId.Value, playlist.SourceVersion, playlist.AudioOrdinal, "index.m3u8");
            httpContext.Response.OnStarting(AddNoSniffOnBinarySuccessAsync, httpContext);
            return TypedResults.Bytes(Encoding.UTF8.GetBytes(playlist.Content), playlist.ContentType);
        }
        catch (Exception exception) when (exception is LibraryFileAccessDeniedException or NotFoundException)
        {
            StreamEndpointLog.AuthorizationDenied(logger, movieId.Value, "index.m3u8");
            return HlsNotFoundProblem();
        }
        catch (Exception exception) when (exception is HlsPreparingException or HlsBusyException)
        {
            StreamEndpointLog.Waiting(logger, movieId.Value, string.Empty, -1, exception.GetType().Name);
            throw;
        }
        catch (Exception exception) when (!IsCatalogException(exception) && exception is not OperationCanceledException)
        {
            logger.LogError(exception, "HLS playlist request failed for movie {MovieId}.", movieId.Value);
            return HlsGenerationFailedProblem();
        }
    }

    private static async Task<IResult> HlsInitAsync(
        int id,
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        IStreamConversionService conversionService,
        ILoggerFactory loggerFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        await HlsMediaAsync(
            id,
            handler,
            scanner,
            reader,
            conversionService,
            loggerFactory,
            httpContext,
            "init.mp4",
            -1,
            Mp4ContentType,
            cancellationToken).ConfigureAwait(false);

    private static async Task<IResult> HlsSegmentAsync(
        int id,
        int segment,
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        IStreamConversionService conversionService,
        ILoggerFactory loggerFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        await HlsMediaAsync(
            id,
            handler,
            scanner,
            reader,
            conversionService,
            loggerFactory,
            httpContext,
            "seg-" + segment.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".m4s",
            segment,
            HlsSegmentContentType,
            cancellationToken).ConfigureAwait(false);

    private static async Task<IResult> HlsMediaAsync(
        int id,
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        IStreamConversionService conversionService,
        ILoggerFactory loggerFactory,
        HttpContext httpContext,
        string fileName,
        int segment,
        string contentType,
        CancellationToken cancellationToken)
    {
        if (!MovieId.TryCreate(id, out var movieId))
        {
            return HlsNotFoundProblem();
        }

        var logger = loggerFactory.CreateLogger(LoggerCategory);
        StreamReaderLease? lease = null;
        var delivered = false;
        try
        {
            var primary = await ResolveHlsSourceAsync(handler, reader, scanner, movieId, cancellationToken)
                .ConfigureAwait(false);
            var playlist = await conversionService
                .GetHlsPlaylistAsync(movieId.Value, primary.Path.Value, cancellationToken)
                .ConfigureAwait(false);
            if (segment >= playlist.SegmentCount)
            {
                return HlsNotFoundProblem();
            }

            lease = await conversionService
                .OpenHlsMediaAsync(
                    movieId.Value,
                    primary.Path.Value,
                    playlist.AudioOrdinal,
                    fileName,
                    segment,
                    cancellationToken)
                .ConfigureAwait(false);
            StreamEndpointLog.Served(
                logger, movieId.Value, playlist.SourceVersion, playlist.AudioOrdinal, fileName);
            httpContext.Response.OnStarting(AddNoSniffOnBinarySuccessAsync, httpContext);
            delivered = true;
            return TypedResults.Stream(lease.Stream, contentType, enableRangeProcessing: false);
        }
        catch (Exception exception) when (exception is LibraryFileAccessDeniedException or NotFoundException)
        {
            StreamEndpointLog.AuthorizationDenied(logger, movieId.Value, fileName);
            return HlsNotFoundProblem();
        }
        catch (Exception exception) when (exception is HlsPreparingException or HlsBusyException)
        {
            StreamEndpointLog.Waiting(logger, movieId.Value, string.Empty, -1, exception.GetType().Name);
            throw;
        }
        catch (Exception exception) when (!IsCatalogException(exception) && exception is not OperationCanceledException)
        {
            logger.LogError(exception, "HLS media request failed for movie {MovieId}.", movieId.Value);
            return HlsGenerationFailedProblem();
        }
        finally
        {
            if (!delivered)
            {
                lease?.Dispose();
            }
        }
    }

    private static async Task<PrimaryVideo> ResolveHlsSourceAsync(
        IQueryHandler<GetMovieDetailsQuery, MovieDetails> handler,
        ILibraryFileReader reader,
        IMediaLibraryScanner scanner,
        MovieId movieId,
        CancellationToken cancellationToken)
    {
        var details = await handler.HandleAsync(new GetMovieDetailsQuery(movieId), cancellationToken)
            .ConfigureAwait(false);
        reader.AuthorizeFolder(details.Path);
        return scanner.ResolvePrimaryVideo(details.Path);
    }

    private static bool IsCatalogException(Exception exception) => exception is
        HlsDirectPlayException or HlsRequiredException or HlsPreparingException or HlsBusyException
        or HlsGenerationFailedException or HlsMediaNotFoundException;

    private static IResult HlsNotFoundProblem() => StreamProblem(
        StatusCodes.Status404NotFound, StreamProblemCatalog.NotFoundTitle, StreamProblemCatalog.NotFoundType);

    private static IResult HlsGenerationFailedProblem() => StreamProblem(
        StatusCodes.Status500InternalServerError,
        StreamProblemCatalog.GenerationFailedTitle,
        StreamProblemCatalog.GenerationFailedType);

    private static IResult StreamProblem(int status, string title, string type) =>
        TypedResults.Problem(title: title, type: type, statusCode: status);

    private static Task AddNoSniffOnBinarySuccessAsync(object state)
    {
        var httpContext = (HttpContext)state;
        if (httpContext.Response.StatusCode is StatusCodes.Status200OK or StatusCodes.Status206PartialContent)
        {
            httpContext.Response.Headers[ContentTypeOptionsHeader] = NoSniffValue;
        }

        return Task.CompletedTask;
    }

    private static string ResolveContentType(FileExtensionContentTypeProvider provider, MediaFormat format) =>
        provider.TryGetContentType("." + format.Extension, out var contentType) ? contentType : BinaryContentType;

    private sealed class StreamDelivery(Stream inner, int movieId, ILogger logger, IDisposable? owned = null) : Stream
    {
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

        public override int Read(byte[] buffer, int offset, int count)
        {
            try
            {
                return inner.Read(buffer, offset, count);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or OperationCanceledException)
            {
                LogFailure(exception);
                throw;
            }
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await inner.ReadAsync(buffer, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or OperationCanceledException)
            {
                LogFailure(exception);
                throw;
            }
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            ReadAsync(new Memory<byte>(buffer, offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    inner.Dispose();
                }
                finally
                {
                    owned?.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        private void LogFailure(Exception exception) =>
            logger.LogWarning(
                "Stream delivery for movie {MovieId} failed after the response started with {Failure}.",
                movieId,
                exception.GetType().Name);
    }
}
