using Microsoft.EntityFrameworkCore;

namespace LamuFlix.ArchitectureTests.Fixtures.Valid;

public sealed class Program
{
    public static string ContextName => typeof(DbContext).Name;
}
