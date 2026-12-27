using LamuFlix.Core.Library;

namespace LamuFlix.Core.Features.Library;

public sealed record GetPeopleQuery
{
    public PersonLookup? Lookup { get; init; }
}
