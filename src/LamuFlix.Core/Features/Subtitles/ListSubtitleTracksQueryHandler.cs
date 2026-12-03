using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed class ListSubtitleTracksQueryHandler(
    IMovieCatalog catalog,
    IMediaLibraryScanner scanner,
    ILibraryFileReader reader,
    ISubtitleDownloadRecordStore downloadRecords)
    : IQueryHandler<ListSubtitleTracksQuery, ListSubtitleTracksResult>
{
    public async Task<ListSubtitleTracksResult> HandleAsync(
        ListSubtitleTracksQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        SubtitleDiagnostics.TagMovie(query.Id);
        try
        {
            var movie = await SubtitleMovieResolution.ResolveAsync(catalog, scanner, reader, query.Id, cancellationToken);

            var fileNames = reader.EnumerateFiles(movie.Folder);
            var sidecars = SubtitleSidecarDiscovery.Discover(movie.PrimaryFileName, fileNames);

            var entries = new List<SubtitleTrackRankingEntry>(sidecars.Count);
            if (sidecars.Count > 0)
            {
                var records = await downloadRecords.ReadByMovieAsync(query.Id, cancellationToken);
                var byPath = records.ToDictionary(
                    record => SubtitleDownloadPath.Canonicalize(record.RelativePath),
                    StringComparer.Ordinal);

                foreach (var sidecar in sidecars)
                {
                    byPath.TryGetValue(
                        SubtitleDownloadPath.Canonicalize(sidecar.FileName),
                        out var record);
                    entries.Add(new SubtitleTrackRankingEntry(
                        new SubtitleTrack(
                            SubtitleTrackToken.For(query.Id, sidecar.FileName),
                            sidecar.Label,
                            sidecar.Language,
                            sidecar.IsDefault),
                        record));
                }
            }

            return new ListSubtitleTracksResult(SubtitleTrackRanking.Rank(entries));
        }
        catch (Exception exception) when (exception is NotFoundException or ValidationException or LibraryFileAccessDeniedException)
        {
            SubtitleDiagnostics.TagFailure(exception);
            throw;
        }
    }
}
