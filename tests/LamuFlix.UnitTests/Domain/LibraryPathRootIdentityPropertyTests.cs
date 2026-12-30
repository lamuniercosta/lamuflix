using FsCheck.Xunit;
using LamuFlix.Core.Domain;

namespace LamuFlix.UnitTests.Domain;

public sealed class LibraryPathRootIdentityPropertyTests
{
    private const string Root = "C:/library";

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool ResolvesToLibraryRoot_OnlyAgreesWithCanonicalRootIdentity(NonEmptyString raw)
    {
        var value = raw.Get;
        var resolves = LibraryPath.ResolvesToLibraryRoot(value, Root);
        var canonicalises = LibraryPath.TryCanonicalizeUnderRoot(value, Root, out var canonical);

        return resolves == (canonicalises && LibraryPath.IsRootIdentity(canonical));
    }
}
