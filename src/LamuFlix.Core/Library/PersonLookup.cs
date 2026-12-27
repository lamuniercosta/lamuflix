using System.Collections.Generic;

namespace LamuFlix.Core.Library;

public abstract record PersonLookup
{
    public sealed record Search(string Text, int Limit) : PersonLookup;

    public sealed record ByIds(IReadOnlyList<int> Ids) : PersonLookup;

    public sealed record MovieCast(int MovieId) : PersonLookup;
}
