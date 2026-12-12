using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Library;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Library;

public sealed class GetFolderCollectionsQueryHandlerTests
{
    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly GetFolderCollectionsQueryHandler handler;

    public GetFolderCollectionsQueryHandlerTests()
    {
        handler = new GetFolderCollectionsQueryHandler(catalog);
    }

    [Fact]
    public async Task HandleAsync_StoredFolderCollections_ReturnsFacetsFromCatalog()
    {
        // arrange
        IReadOnlyList<FolderCollectionFacet> expected = [new FolderCollectionFacet("007 James Bond Collection", 2), new FolderCollectionFacet("Dune Collection", 1)]; var ct = CancellationToken.None;
        catalog.GetFolderCollectionsAsync(ct).Returns(expected);

        // act
        var result = await handler.HandleAsync(new GetFolderCollectionsQuery(), ct);

        // assert
        result.ShouldBe(expected);
        await catalog.Received(1).GetFolderCollectionsAsync(ct);
    }

    [Fact]
    public async Task HandleAsync_NoStoredFolderCollections_ReturnsEmptyFacets()
    {
        // arrange
        var ct = CancellationToken.None;
        catalog.GetFolderCollectionsAsync(ct).Returns([]);

        // act
        var result = await handler.HandleAsync(new GetFolderCollectionsQuery(), ct);

        // assert
        result.ShouldBeEmpty();
        await catalog.Received(1).GetFolderCollectionsAsync(ct);
    }
}
