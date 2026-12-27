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
        var entriesByGenre = IndexEntriesBySubject(entries, byMovie, identities => identities.Genres, include);

        var rows = new List<RecommendationCandidateRow>();
        foreach (var genre in genres.Values.OrderBy(genre => genre.Id))
        {
            if (!entriesByGenre.TryGetValue(genre.Id, out var films) || films.Count == 0)
            {
                continue;
            }

            List<RecommendationRowItem> items = [.. RecommendationRowPoolOrdering.Itemize(
                RecommendationRowPoolOrdering.ByRating(films))];
            rows.Add(new RecommendationCandidateRow(
                kind,
                new RecommendationRowSubject(genre.Id, genre.Name),
                null,
                items));
        }

        return rows;
    }

    private static Dictionary<int, List<RecommendationLibraryEntry>> IndexEntriesBySubject(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> subjectsOf,
        Func<RecommendationLibraryEntry, bool>? include = null)
    {
        var index = new Dictionary<int, List<RecommendationLibraryEntry>>();
        var seenInEntry = new HashSet<int>();
        foreach (var entry in entries)
        {
            if (include is not null && !include(entry))
            {
                continue;
            }

            if (!byMovie.TryGetValue(entry.Id, out var movieIdentities))
            {
                continue;
            }

            AddEntrySubjects(index, seenInEntry, entry, subjectsOf(movieIdentities));
        }

        return index;
    }

    private static void AddEntrySubjects(
        Dictionary<int, List<RecommendationLibraryEntry>> index,
        HashSet<int> seenInEntry,
        RecommendationLibraryEntry entry,
        IReadOnlyList<RecommendationEntityIdentity> subjects)
    {
        seenInEntry.Clear();
        foreach (var subject in subjects)
        {
            if (!seenInEntry.Add(subject.Id))
            {
                continue;
            }

            if (!index.TryGetValue(subject.Id, out var list))
            {
                list = [];
                index[subject.Id] = list;
            }

            list.Add(entry);
        }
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
        var entriesByPerson = IndexEntriesBySubject(entries, byMovie, peopleOf);

        var rows = new List<RecommendationCandidateRow>();
        foreach (var person in people.Values.OrderBy(person => person.Name, StringComparer.Ordinal).ThenBy(person => person.Id))
        {
            if (!entriesByPerson.TryGetValue(person.Id, out var films) || !IsEligiblePerson(films))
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
