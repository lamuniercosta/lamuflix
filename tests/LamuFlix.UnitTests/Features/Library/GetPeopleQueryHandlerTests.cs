using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Library;
using LamuFlix.Core.Library;
using LamuFlix.Core.Ports;
using NSubstitute;

namespace LamuFlix.UnitTests.Features.Library;

public sealed class GetPeopleQueryHandlerTests
{
    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly GetPeopleQueryHandler handler;

    public GetPeopleQueryHandlerTests()
    {
        handler = new GetPeopleQueryHandler(catalog);
    }

    [Fact]
    public async Task HandleAsync_StoredActors_ReturnsFacetsFromCatalog()
    {
        // arrange
        IReadOnlyList<PersonFacet> expected = [new PersonFacet(1, "Ada"), new PersonFacet(2, "Bert")];
        var ct = CancellationToken.None;
        catalog.GetPeopleAsync(ct).Returns(expected);

        // act
        var result = await handler.HandleAsync(new GetPeopleQuery(), ct);

        // assert
        result.ShouldBe(expected);
        await catalog.Received(1).GetPeopleAsync(ct);
    }

    [Fact]
    public async Task HandleAsync_NoStoredActors_ReturnsEmptyFacets()
    {
        // arrange
        var ct = CancellationToken.None;
        catalog.GetPeopleAsync(ct).Returns([]);

        // act
        var result = await handler.HandleAsync(new GetPeopleQuery(), ct);

        // assert
        result.ShouldBeEmpty();
        await catalog.Received(1).GetPeopleAsync(ct);
    }

    [Fact]
    public async Task HandleAsync_LookupGiven_ReturnsLookupResultFromCatalog()
    {
        // arrange
        IReadOnlyList<PersonFacet> expected = [new PersonFacet(1, "Ada")];
        IReadOnlyList<PersonFacet> unexpected = [new PersonFacet(2, "Bert")];
        var lookup = new PersonLookup.Search("Ada", 8);
        var ct = CancellationToken.None;
        catalog.LookupPeopleAsync(lookup, ct).Returns(expected);
        catalog.GetPeopleAsync(ct).Returns(unexpected);

        // act
        var result = await handler.HandleAsync(new GetPeopleQuery { Lookup = lookup }, ct);

        // assert
        result.ShouldBe(expected);
        await catalog.Received(1).LookupPeopleAsync(lookup, ct);
        await catalog.DidNotReceive().GetPeopleAsync(ct);
    }
}
