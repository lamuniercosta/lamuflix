using System;
using System.IO;
using System.Text.RegularExpressions;

namespace LamuFlix.UnitTests;

/// <summary>
/// Compose must only ever serve the committed sample library; the real library is reachable through the
/// home cluster alone. These checks fail if a host-path variable or a non-sample mount source comes back.
/// </summary>
public sealed class ComposeLibraryMountTests
{
    private const string RootMarkerFileName = "Directory.Packages.props";
    private const int RootWalkLimit = 8;
    private const string ComposeFileName = "docker-compose.yml";
    private const string LibraryTarget = ":/media/library";
    private const string SampleLibrarySource = "./docker/sample-library";
    private const string LibraryPathVariable = "LIBRARY_PATH";
    private static readonly Regex NonCommentLine = new(@"^\s*[^\s#]", RegexOptions.CultureInvariant);

    [Fact]
    public void Compose_DoesNotReadALibraryPathVariable()
    {
        // arrange
        var compose = ReadComposeCodeLines();

        // act
        var offenders = Array.FindAll(compose, line => line.Contains(LibraryPathVariable, StringComparison.Ordinal));

        // assert
        Assert.Empty(offenders);
    }

    [Fact]
    public void Compose_MountsOnlyTheSampleLibraryIntoTheContainerLibraryRoot()
    {
        // arrange
        var compose = ReadComposeCodeLines();

        // act
        var libraryMounts = Array.FindAll(compose, line => line.Contains(LibraryTarget, StringComparison.Ordinal));

        // assert
        Assert.NotEmpty(libraryMounts);
        Assert.All(libraryMounts, mount => Assert.StartsWith($"- {SampleLibrarySource}{LibraryTarget}", mount.TrimStart(), StringComparison.Ordinal));
    }

    [Fact]
    public void Compose_PinsLibraryRootPathForEveryApiService()
    {
        // arrange
        var compose = ReadComposeCodeLines();

        // act
        var pins = Array.FindAll(compose, line => line.Trim() == "Library__RootPath: /media/library");

        // assert
        Assert.Equal(2, pins.Length);
    }

    private static string[] ReadComposeCodeLines()
    {
        var path = Path.Combine(FindRepositoryRoot(), ComposeFileName);
        return Array.FindAll(File.ReadAllLines(path), line => NonCommentLine.IsMatch(line));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var step = 0; step < RootWalkLimit && directory is not null; step++, directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, RootMarkerFileName)))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Could not find {RootMarkerFileName} within {RootWalkLimit} levels of {AppContext.BaseDirectory}.");
    }
}
