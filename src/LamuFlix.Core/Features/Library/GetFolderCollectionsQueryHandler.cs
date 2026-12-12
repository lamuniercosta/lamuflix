using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Library;

public sealed class GetFolderCollectionsQueryHandler(IMovieCatalog catalog)
    : IQueryHandler<GetFolderCollectionsQuery, IReadOnlyList<FolderCollectionFacet>>
{
    public Task<IReadOnlyList<FolderCollectionFacet>> HandleAsync(
        GetFolderCollectionsQuery query,
        CancellationToken cancellationToken) =>
        catalog.GetFolderCollectionsAsync(cancellationToken);
}
