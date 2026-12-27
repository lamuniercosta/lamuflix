using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;

namespace LamuFlix.Core.Ports;

public interface IMovieCatalog
{
    Task<PagedResult<MovieSummary>> BrowseAsync(MovieQuery query, CancellationToken ct);

    Task<MovieDetails?> GetDetailsAsync(MovieId id, CancellationToken ct);

    Task<IReadOnlyList<GenreFacet>> GetGenresAsync(CancellationToken ct);

    Task<IReadOnlyList<FolderCollectionFacet>> GetFolderCollectionsAsync(CancellationToken ct);

    Task<GenreCounts> GetGenreCountsAsync(CancellationToken ct);

    Task<KeywordCounts> GetKeywordCountsAsync(CancellationToken ct);

    Task<IReadOnlyList<PersonFacet>> GetPeopleAsync(CancellationToken ct);

    Task<IReadOnlyList<PersonFacet>> LookupPeopleAsync(PersonLookup lookup, CancellationToken ct);

    Task<IReadOnlyList<DirectorFacet>> GetDirectorsAsync(CancellationToken ct);
}

public sealed record GenreFacet(int Id, string Name, int MovieCount);
public sealed record FolderCollectionFacet(string Name, int MovieCount);
public sealed record PersonFacet(int Id, string Name);
public sealed record DirectorFacet(int Id, string Name, int MovieCount);
