using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed class GetSubtitleTimingQueryHandler(
    IMovieCatalog catalog,
    IMediaLibraryScanner scanner,
    ILibraryFileReader reader,
    ISubtitleTimingService timingService)
    : IQueryHandler<GetSubtitleTimingQuery, SubtitleTimingResult>
{
    public async Task<SubtitleTimingResult> HandleAsync(
        GetSubtitleTimingQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        SubtitleDiagnostics.TagMovie(query.Id);
        try
        {
            var movie = await SubtitleMovieResolution.ResolveAsync(catalog, scanner, reader, query.Id, cancellationToken);
            var fileName = SubtitleTrackFileLookup.ResolveFileName(
                reader,
                query.Id,
                movie.Folder,
                movie.PrimaryFileName,
                query.TrackId);
            var subtitlePath = SubtitleMovieResolution.CombinePath(movie.Folder, fileName);
            return new SubtitleTimingResult(timingService.GetOrStart(
                reader.ResolveFilePath(movie.PrimaryPath),
                reader.ResolveFilePath(subtitlePath)));
        }
        catch (Exception exception) when (exception is NotFoundException or ValidationException or LibraryFileAccessDeniedException)
        {
            SubtitleDiagnostics.TagFailure(exception);
            throw;
        }
    }
}
