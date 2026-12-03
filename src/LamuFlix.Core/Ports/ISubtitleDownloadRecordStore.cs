using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Ports;

public interface ISubtitleDownloadRecordStore
{
    Task UpsertAsync(SubtitleDownloadProvenance download, CancellationToken cancellationToken);

    Task<IReadOnlyList<SubtitleDownloadProvenance>> ReadByMovieAsync(
        MovieId movieId,
        CancellationToken cancellationToken);
}
