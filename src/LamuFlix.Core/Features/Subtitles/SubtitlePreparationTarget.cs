using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record SubtitlePreparationTarget(
    LibraryPath Folder,
    LibraryPath PrimaryFile,
    string PrimaryFileName,
    string Title)
{
    public string? ImdbId { get; private init; }

    public int? TmdbId { get; private init; }

    public int? Year { get; private init; }

    public static async Task<SubtitlePreparationTarget> ResolveAsync(
        IMovieCatalog catalog,
        IMediaLibraryScanner scanner,
        ILibraryFileReader reader,
        MovieId movieId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(movieId);

        var details = await catalog.GetDetailsAsync(movieId, cancellationToken)
            ?? throw new NotFoundException();

        reader.AuthorizeFolder(details.Path);

        var primary = ResolvePrimaryVideo(scanner, details.Path);

        return BuildTarget(details, primary);
    }

    private static SubtitlePreparationTarget BuildTarget(MovieDetails details, PrimaryVideo primary) =>
        new(
            details.Path,
            primary.Path,
            Path.GetFileName(primary.Path.Value),
            details.Title)
        {
            ImdbId = details.Metadata?.ImdbId?.Value,
            TmdbId = ResolveTmdbId(details),
            Year = details.Metadata?.ReleaseYear?.Value,
        };

    private static int? ResolveTmdbId(MovieDetails details) =>
        details.Metadata is { TmdbId: > 0 } metadata ? metadata.TmdbId : null;

    private static PrimaryVideo ResolvePrimaryVideo(IMediaLibraryScanner scanner, LibraryPath folder)
    {
        try
        {
            return scanner.ResolvePrimaryVideo(folder);
        }
        catch (InvalidTransitionException)
        {
            throw new NotFoundException();
        }
    }
}
