using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Ports;

public interface ISubtitleProvider
{
    string ProviderId => string.Empty;

    IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => SubtitleSearchCapabilities.All;

    bool IsCredentialFree => false;

    Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken);

    Task<SubtitleDownload> DownloadAsync(SubtitleCandidate candidate, CancellationToken cancellationToken);
}
