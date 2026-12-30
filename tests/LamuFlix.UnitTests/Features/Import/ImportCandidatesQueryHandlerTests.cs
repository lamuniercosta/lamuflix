using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Import;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Import;

public sealed class ImportCandidatesQueryHandlerTests
{
    private readonly ILibraryFolderDiscovery discovery = Substitute.For<ILibraryFolderDiscovery>();
    private readonly IMovieRepository movies = Substitute.For<IMovieRepository>();

    [Fact]
    public async Task HandleAsync_Mixed_ReturnsOnlyNewInOrder()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var imported = Folder("Heat");
        var firstNew = Folder("Alpha");
        var secondNew = Folder("Bravo");
        movies.SnapshotMoviePathsAsync(ct).Returns(new List<LibraryPath> { imported });
        discovery.DiscoverAsync(TestContext.Current.CancellationToken)
            .Returns(AsyncFolders([firstNew, imported, secondNew]));
        var handler = new ImportCandidatesQueryHandler(discovery, movies);

        // act
        var result = await handler.HandleAsync(new ImportCandidatesQuery(), ct);

        // assert
        result.NewFolders.Select(path => path.Value).ShouldBe([firstNew.Value, secondNew.Value]);
    }

    [Fact]
    public async Task HandleAsync_CaseOnlyDuplicate_ReturnsSkipped()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var imported = Folder("Heat");
        var duplicate = Folder("HEAT");
        movies.SnapshotMoviePathsAsync(ct).Returns(new List<LibraryPath> { imported });
        discovery.DiscoverAsync(TestContext.Current.CancellationToken).Returns(AsyncFolders([duplicate]));
        var handler = new ImportCandidatesQueryHandler(discovery, movies);

        // act
        var result = await handler.HandleAsync(new ImportCandidatesQuery(), ct);

        // assert
        result.NewFolders.ShouldBeEmpty();
    }

    private static LibraryPath Folder(string value) => new(value);

    private static async IAsyncEnumerable<LibraryPath> AsyncFolders(IReadOnlyList<LibraryPath> folders)
    {
        foreach (var folder in folders)
        {
            yield return folder;
        }

        await Task.CompletedTask;
    }
}
