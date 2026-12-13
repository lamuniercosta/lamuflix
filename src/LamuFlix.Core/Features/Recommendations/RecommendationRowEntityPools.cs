using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Features.Recommendations;

public static class RecommendationRowEntityPools
{
    private const int MinimumLibraryFilmsForPerson = 3;

    public static IReadOnlyList<RecommendationCandidateRow> GenreToWatch(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities)
    {
        var byMovie = IdentitiesByMovie(entries, identities);

        return RowsForGenres(
            entries,
            byMovie,
            RecommendationRowKind.GenreToWatch,
            entry => RecommendationRowCatalogPools.IsUnwatched(entry));
    }

    public static IReadOnlyList<RecommendationCandidateRow> GenreLoved(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities)
    {
        var byMovie = IdentitiesByMovie(entries, identities);

        return RowsForGenres(
            entries,
            byMovie,
            RecommendationRowKind.GenreLoved,
            entry => entry.IsWatched && entry.Review.IsLiked);
    }

    public static IReadOnlyList<RecommendationCandidateRow> DecadeLoved(
        IReadOnlyList<RecommendationLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return
        [
            .. entries
                .Where(entry => entry.Review.IsLiked && !entry.Review.IsDisliked && ReleaseYearOf(entry) is not null)
                .GroupBy(entry => DecadeStart(ReleaseYearOf(entry).GetValueOrDefault()))
                .OrderBy(group => group.Key)
                .Select(group => new RecommendationCandidateRow(
                    RecommendationRowKind.DecadeLoved,
                    new RecommendationRowSubject(group.Key, group.Key.ToString(CultureInfo.InvariantCulture)),
                    null,
                    RecommendationRowPoolOrdering.Itemize(RecommendationRowPoolOrdering.ByRating(group))))
                .Where(row => row.Items.Count > 0),
        ];
    }

    public static IReadOnlyList<RecommendationCandidateRow> Director(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities) =>
        RowsForPeople(
            entries,
            IdentitiesByMovie(entries, identities),
            RecommendationRowKind.Director,
            row => row.Directors);

    public static IReadOnlyList<RecommendationCandidateRow> Actor(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities) =>
        RowsForPeople(
            entries,
            IdentitiesByMovie(entries, identities),
            RecommendationRowKind.Actor,
            row => row.Actors);

    private static IReadOnlyList<RecommendationCandidateRow> RowsForGenres(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntry, bool> include)
    {
        var genres = SubjectsById(byMovie.Values, identities => identities.Genres);

        var rows = new List<RecommendationCandidateRow>();
        foreach (var genre in genres.Values.OrderBy(genre => genre.Id))
        {
            var items = GenreItems(entries, byMovie, include, genre.Id);
            if (items.Count > 0)
            {
                rows.Add(new RecommendationCandidateRow(
                    kind,
                    new RecommendationRowSubject(genre.Id, genre.Name),
                    null,
                    items));
            }
        }

        return rows;
    }

    private static List<RecommendationRowItem> GenreItems(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        Func<RecommendationLibraryEntry, bool> include,
        int genreId)
    {
        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(entry => include(entry)
                && byMovie.TryGetValue(entry.Id, out var movieIdentities)
                && movieIdentities.Genres.Any(item => item.Id == genreId)));
        return [.. RecommendationRowPoolOrdering.Itemize(pool)];
    }

    private static Dictionary<int, RecommendationEntityIdentity> SubjectsById(
        IEnumerable<RecommendationLibraryEntryIdentities> rows,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> subjectsOf)
    {
        var subjects = new Dictionary<int, RecommendationEntityIdentity>();
        foreach (var identities in rows)
        {
            foreach (var subject in subjectsOf(identities))
            {
                subjects[subject.Id] = subject;
            }
        }

        return subjects;
    }

    private static IReadOnlyList<RecommendationCandidateRow> RowsForPeople(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> peopleOf)
    {
        var people = SubjectsById(byMovie.Values, peopleOf);

        var rows = new List<RecommendationCandidateRow>();
        foreach (var person in people.Values.OrderBy(person => person.Name, StringComparer.Ordinal).ThenBy(person => person.Id))
        {
            var films = PersonFilms(entries, byMovie, peopleOf, person.Id);
            if (!IsEligiblePerson(films))
            {
                continue;
            }

            var items = RecommendationRowPoolOrdering.Itemize(OrderedForPerson(films)).ToList();
            if (items.Count > 0)
            {
                rows.Add(new RecommendationCandidateRow(
                    kind,
                    new RecommendationRowSubject(person.Id, person.Name),
                    null,
                    items));
            }
        }

        return rows;
    }

    private static List<RecommendationLibraryEntry> PersonFilms(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> peopleOf,
        int personId) =>
        [.. entries.Where(entry => byMovie.TryGetValue(entry.Id, out var movieIdentities)
            && peopleOf(movieIdentities).Any(item => item.Id == personId))];

    private static bool IsEligiblePerson(IReadOnlyList<RecommendationLibraryEntry> films) =>
        films.Count >= MinimumLibraryFilmsForPerson && films.Any(entry => entry.Review.IsLiked);

    private static IEnumerable<RecommendationLibraryEntry> OrderedForPerson(
        IReadOnlyList<RecommendationLibraryEntry> films) =>
        RecommendationRowPoolOrdering.ByRating(films.Where(RecommendationRowCatalogPools.IsUnwatched))
            .Concat(RecommendationRowPoolOrdering.ByRating(
                films.Where(entry => entry.IsWatched && entry.Review.IsLiked)))
            .Concat(RecommendationRowPoolOrdering.ByRating(
                films.Where(entry => entry.IsWatched && !entry.Review.IsLiked && !entry.Review.IsDisliked)));

    private static IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> IdentitiesByMovie(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(identities);

        var entryIds = new HashSet<MovieId>(entries.Select(entry => entry.Id));
        return identities
            .Where(row => entryIds.Contains(row.MovieId))
            .GroupBy(row => row.MovieId)
            .ToDictionary(group => group.Key, group => group.First());
    }

    private static int? ReleaseYearOf(RecommendationLibraryEntry entry) =>
        entry.Features.ReleaseYear?.Value ?? entry.Summary.ReleaseYear;

    private static int DecadeStart(int year) => year - (year % 10);
}
