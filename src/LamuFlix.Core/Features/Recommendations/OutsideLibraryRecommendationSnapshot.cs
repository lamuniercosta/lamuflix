using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record OutsideLibraryMarkedSeed(
    int MarkedTmdbId,
    string Title,
    OutsideLibraryChoice Choice);

public sealed record OutsideLibraryRecommendationContribution(
    MovieId SourceMovieId,
    string SeedTitle,
    Review Review,
    bool IsWatched,
    bool IsInWatchlist,
    int TmdbId,
    string? CandidateTitle,
    int? CandidateReleaseYear,
    string? CandidatePosterPath,
    OutsideLibraryMarkedSeed? MarkedSeed = null);

public sealed record OutsideLibraryMovieIdentity(
    int? TmdbId,
    string Title,
    int? ReleaseYear);

public sealed record OutsideLibraryAdmissionDiagnostics(
    int ImdbFloorRejected,
    int EvidenceDeferred,
    string? EvidenceLimit);

public sealed record OutsideLibraryRecommendationSnapshot
{
    public OutsideLibraryRecommendationSnapshot(
        IReadOnlyList<OutsideLibraryRecommendationContribution> contributions,
        IReadOnlyList<OutsideLibraryMovieIdentity> library,
        IReadOnlyList<OutsideLibraryRecommendation>? admittedCards = null)
    {
        ArgumentNullException.ThrowIfNull(contributions);
        ArgumentNullException.ThrowIfNull(library);

        Contributions = contributions;
        Library = library;
        AdmittedCards = admittedCards;
    }

    // ReSharper disable once MemberCanBePrivate.Global // with-expressions require the init accessor
    public IReadOnlyList<OutsideLibraryRecommendationContribution> Contributions { get; init; }

    public IReadOnlyList<OutsideLibraryMovieIdentity> Library { get; init; }

    public IReadOnlyList<OutsideLibraryRecommendation>? AdmittedCards { get; init; }

    public int ServedBatch { get; init; } = 1;

    public OutsideLibraryAdmissionDiagnostics? AdmissionDiagnostics { get; init; }

    public OutsideLibraryRecommendationSnapshot WithoutChosenIds(IReadOnlySet<int> chosenTmdbIds)
    {
        ArgumentNullException.ThrowIfNull(chosenTmdbIds);
        if (chosenTmdbIds.Count == 0)
        {
            return this;
        }

        return this with
        {
            Contributions = [.. Contributions
                .Where(contribution => !chosenTmdbIds.Contains(contribution.TmdbId))],
            AdmittedCards = AdmittedCards is null
                ? null
                : [.. AdmittedCards.Where(card => !chosenTmdbIds.Contains(card.TmdbId))],
        };
    }
}
