using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowEntityPoolsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GenreToWatch_OneRowPerGenre_UnwatchedInRatingOrderWithGenreSubject()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Drama Unwatched", rating: 8.0m),
            Entry(2, "Drama Watched", watched: true, rating: 9.5m),
            Entry(3, "Drama Disliked", review: Review.Disliked, rating: 9.9m),
            Entry(4, "Comedy Unwatched", rating: 9.0m),
            Entry(5, "Horror Watched Only", watched: true, rating: 9.0m),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")]),
            Identities(2, genres: [Facet(10, "Drama")]),
            Identities(3, genres: [Facet(10, "Drama")]),
            Identities(4, genres: [Facet(20, "Comedy")]),
            Identities(5, genres: [Facet(30, "Horror")]),
        };

        // act
        var rows = RecommendationRowEntityPools.GenreToWatch(entries, identities);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Kind.ShouldBe(RecommendationRowKind.GenreToWatch);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(10, "Drama"));
        rows[0].Key.ShouldBe("genreToWatch:10");
        ItemIds(rows[0]).ShouldBe([1]);
        rows[1].Subject.ShouldBe(new RecommendationRowSubject(20, "Comedy"));
        ItemIds(rows[1]).ShouldBe([4]);
    }

    [Fact]
    public void GenreLoved_OneRowPerGenre_LikedWatchedInRatingOrder()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Drama Loved Low", watched: true, liked: true, rating: 7.0m),
            Entry(2, "Drama Loved Top", watched: true, liked: true, rating: 9.0m),
            Entry(3, "Drama Loved Unwatched", liked: true, rating: 9.9m),
            Entry(4, "Drama Watched Not Liked", watched: true, rating: 9.9m),
            Entry(5, "Comedy Loved", watched: true, liked: true, rating: 8.0m),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")]),
            Identities(2, genres: [Facet(10, "Drama")]),
            Identities(3, genres: [Facet(10, "Drama")]),
            Identities(4, genres: [Facet(10, "Drama")]),
            Identities(5, genres: [Facet(20, "Comedy")]),
        };

        // act
        var rows = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(10, "Drama"));
        rows[0].SeeAll.ShouldBeNull();
        ItemIds(rows[0]).ShouldBe([2, 1]);
        ItemIds(rows[1]).ShouldBe([5]);
    }

    [Fact]
    public void DecadeLoved_OneRowPerDecade_LikedInRatingOrderSingleFilmDecadeIncluded()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Nineties Top", liked: true, rating: 9.0m, year: 1994),
            Entry(2, "Nineties Low", liked: true, rating: 7.0m, year: 1991),
            Entry(3, "Eighties Only", liked: true, rating: 8.0m, year: 1985),
            Entry(4, "Nineties Not Liked", rating: 9.9m, year: 1999),
            Entry(5, "Nineties Disliked", review: Review.Disliked, rating: 9.9m, year: 1998),
            Entry(6, "No Year Liked", liked: true, rating: 9.9m),
        };

        // act
        var rows = RecommendationRowEntityPools.DecadeLoved(entries);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(1980, "1980"));
        rows[0].Key.ShouldBe("decadeLoved:1980");
        ItemIds(rows[0]).ShouldBe([3]);
        rows[1].Subject.ShouldBe(new RecommendationRowSubject(1990, "1990"));
        ItemIds(rows[1]).ShouldBe([1, 2]);
    }

    [Fact]
    public void Director_AtLeastThreeFilmsAndOneLiked_PartitionUnwatchedLikedWatchedOtherWatched()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Unwatched Low", rating: 7.0m),
            Entry(2, "Unwatched Top", rating: 9.0m),
            Entry(3, "Liked Watched", watched: true, liked: true, rating: 8.0m),
            Entry(4, "Other Watched", watched: true, rating: 9.5m),
            Entry(5, "Disliked Watched", watched: true, review: Review.Disliked, rating: 9.9m),
            Entry(6, "Other Director Film", rating: 9.9m),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(100, "Director A")]),
            Identities(2, directors: [Facet(100, "Director A")]),
            Identities(3, directors: [Facet(100, "Director A")]),
            Identities(4, directors: [Facet(100, "Director A")]),
            Identities(5, directors: [Facet(100, "Director A")]),
            Identities(6, directors: [Facet(200, "Director B")]),
        };

        // act
        var rows = RecommendationRowEntityPools.Director(entries, identities);

        // assert
        rows.Count.ShouldBe(1);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(100, "Director A"));
        rows[0].Key.ShouldBe("director:100");
        ItemIds(rows[0]).ShouldBe([2, 1, 3, 4]);
    }

    [Fact]
    public void Director_LessThanThreeFilmsOrNoLiked_ProducesNoRow()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "One", liked: true),
            Entry(2, "Two"),
            Entry(3, "Three No Likes"),
            Entry(4, "Four No Likes"),
            Entry(5, "Five No Likes"),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(100, "Director A")]),
            Identities(2, directors: [Facet(100, "Director A")]),
            Identities(3, directors: [Facet(200, "Director B")]),
            Identities(4, directors: [Facet(200, "Director B")]),
            Identities(5, directors: [Facet(200, "Director B")]),
        };

        // act / assert
        RecommendationRowEntityPools.Director(entries, identities).ShouldBeEmpty();
    }

    [Fact]
    public void Actor_UsesMainCastIdentitiesOnly_PartitionAndSubject()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "Leading Unwatched", rating: 8.0m),
            Entry(2, "Leading Liked Watched", watched: true, liked: true, rating: 7.0m),
            Entry(3, "Leading Other Watched", watched: true, rating: 9.0m),
            Entry(4, "FullCast Only Film", rating: 9.9m),
            Entry(5, "Another Leading", rating: 9.5m),
        };
        var identities = new[]
        {
            Identities(1, actors: [Facet(300, "Actor A")]),
            Identities(2, actors: [Facet(300, "Actor A")]),
            Identities(3, actors: [Facet(300, "Actor A")]),
            Identities(4, actors: [Facet(400, "Actor B")]),
            Identities(5, actors: [Facet(300, "Actor A")]),
        };

        // act
        var rows = RecommendationRowEntityPools.Actor(entries, identities);

        // assert
        rows.Count.ShouldBe(1);
        rows[0].Subject.ShouldBe(new RecommendationRowSubject(300, "Actor A"));
        rows[0].Key.ShouldBe("actor:300");
        ItemIds(rows[0]).ShouldBe([5, 1, 2, 3]);
    }

    [Fact]
    public void Actor_OnlyTwoMainCastFilms_ReturnsNoRowEvenWithFullCastElsewhere()
    {
        // arrange
        var entries = new[] { Entry(1, "One"), Entry(2, "Two", liked: true), Entry(3, "Three") };
        var identities = new[]
        {
            Identities(1, actors: [Facet(300, "Actor A")]),
            Identities(2, actors: [Facet(300, "Actor A")]),
        };

        // act / assert
        RecommendationRowEntityPools.Actor(entries, identities).ShouldBeEmpty();
    }

    [Fact]
    public void EntityPools_EmptyInputs_ProduceNoRows()
    {
        // arrange
        var entries = Array.Empty<RecommendationLibraryEntry>();
        var identities = Array.Empty<RecommendationLibraryEntryIdentities>();

        // act / assert
        RecommendationRowEntityPools.GenreToWatch(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.GenreLoved(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.DecadeLoved(entries).ShouldBeEmpty();
        RecommendationRowEntityPools.Director(entries, identities).ShouldBeEmpty();
        RecommendationRowEntityPools.Actor(entries, identities).ShouldBeEmpty();
    }

    [Fact]
    public void People_OrdersRowsByNameOrdinalThenId_AndPreservesEntryOrderBeforeByRating()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "First Equal Rating", rating: 8.0m, liked: true),
            Entry(2, "Second Equal Rating", rating: 8.0m),
            Entry(3, "Third Equal Rating", rating: 8.0m),
        };
        var identities = new[]
        {
            Identities(1, directors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")], actors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")]),
            Identities(2, directors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")], actors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")]),
            Identities(3, directors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")], actors: [Facet(20, "b"), Facet(10, "A"), Facet(5, "A")]),
        };

        // act
        var directorRows = RecommendationRowEntityPools.Director(entries, identities);
        var actorRows = RecommendationRowEntityPools.Actor(entries, identities);

        // assert
        directorRows.Select(r => r.Subject).ShouldBe([new(5, "A"), new(10, "A"), new(20, "b")]);
        foreach (var row in directorRows)
        {
            ItemIds(row).ShouldBe([1, 2, 3]);
        }
        actorRows.Select(r => r.Subject).ShouldBe([new(5, "A"), new(10, "A"), new(20, "b")]);
        foreach (var row in actorRows)
        {
            ItemIds(row).ShouldBe([1, 2, 3]);
        }
    }

    [Fact]
    public void Genres_OrdersRowsById_AndPreservesEntryOrderBeforeByRating()
    {
        // arrange
        var entries = new[]
        {
            Entry(10, "First", rating: 8.0m),
            Entry(2, "Second", rating: 8.0m),
            Entry(3, "Loved First", watched: true, liked: true, rating: 7.5m),
            Entry(4, "Loved Second", watched: true, liked: true, rating: 7.5m),
        };
        var identities = new[]
        {
            Identities(10, genres: [Facet(30, "Zebra"), Facet(5, "Alpha")]),
            Identities(2, genres: [Facet(30, "Zebra"), Facet(5, "Alpha")]),
            Identities(3, genres: [Facet(30, "Zebra"), Facet(5, "Alpha")]),
            Identities(4, genres: [Facet(30, "Zebra"), Facet(5, "Alpha")]),
        };

        // act
        var toWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities);
        var loved = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        toWatch.Select(r => r.Subject).ShouldBe([new(5, "Alpha"), new(30, "Zebra")]);
        foreach (var row in toWatch)
        {
            ItemIds(row).ShouldBe([10, 2]);
        }
        loved.Select(r => r.Subject).ShouldBe([new(5, "Alpha"), new(30, "Zebra")]);
        foreach (var row in loved)
        {
            ItemIds(row).ShouldBe([3, 4]);
        }
    }

    [Fact]
    public void DuplicatePersonOrGenreInSameMovie_CountsOnce()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "One", liked: true, watched: true, rating: 8.0m),
            Entry(2, "Two", rating: 7.0m),
        };
        var identities = new[]
        {
            Identities(
                1,
                genres: [Facet(10, "Drama"), Facet(10, "Drama")],
                directors: [Facet(100, "Dir"), Facet(100, "Dir")],
                actors: [Facet(200, "Act"), Facet(200, "Act")]),
            Identities(
                2,
                genres: [Facet(10, "Drama"), Facet(10, "Drama")],
                directors: [Facet(100, "Dir")],
                actors: [Facet(200, "Act")]),
        };

        // act
        var directors = RecommendationRowEntityPools.Director(entries, identities);
        var actors = RecommendationRowEntityPools.Actor(entries, identities);
        var toWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities);
        var loved = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        directors.ShouldBeEmpty();
        actors.ShouldBeEmpty();
        ItemIds(toWatch.Single()).ShouldBe([2]);
        ItemIds(loved.Single()).ShouldBe([1]);
    }

    [Fact]
    public void DuplicateMovieEntryInEntries_KeepsBothEntries()
    {
        // arrange
        var first = Entry(1, "Same Movie", liked: true, watched: true, rating: 8.0m);
        var duplicate = Entry(1, "Same Movie", liked: true, watched: true, rating: 8.0m);
        var other = Entry(2, "Other", rating: 7.0m);
        var entries = new[] { first, duplicate, other };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Drama")], directors: [Facet(100, "Dir")], actors: [Facet(200, "Act")]),
            Identities(2, genres: [Facet(10, "Drama")], directors: [Facet(100, "Dir")], actors: [Facet(200, "Act")]),
        };

        // act
        var directors = RecommendationRowEntityPools.Director(entries, identities);
        var actors = RecommendationRowEntityPools.Actor(entries, identities);
        var toWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities);
        var loved = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        ItemIds(directors.Single()).ShouldBe([2, 1, 1]);
        ItemIds(actors.Single()).ShouldBe([2, 1, 1]);
        ItemIds(toWatch.Single()).ShouldBe([2]);
        ItemIds(loved.Single()).ShouldBe([1, 1]);
    }

    [Fact]
    public void SubjectName_UsesLastNameSeenBySubjectsById()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "One", liked: true, watched: true, rating: 8.0m),
            Entry(2, "Two", rating: 7.0m),
            Entry(3, "Three", rating: 6.0m),
        };
        var identities = new[]
        {
            Identities(1, genres: [Facet(10, "Old Genre")], directors: [Facet(100, "Old Dir")], actors: [Facet(200, "Old Act")]),
            Identities(2, genres: [Facet(10, "Mid Genre")], directors: [Facet(100, "Mid Dir")], actors: [Facet(200, "Mid Act")]),
            Identities(3, genres: [Facet(10, "New Genre")], directors: [Facet(100, "New Dir")], actors: [Facet(200, "New Act")]),
        };

        // act
        var directors = RecommendationRowEntityPools.Director(entries, identities);
        var actors = RecommendationRowEntityPools.Actor(entries, identities);
        var toWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities);
        var loved = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        directors.Single().Subject.ShouldBe(new RecommendationRowSubject(100, "New Dir"));
        actors.Single().Subject.ShouldBe(new RecommendationRowSubject(200, "New Act"));
        toWatch.Single().Subject.ShouldBe(new RecommendationRowSubject(10, "New Genre"));
        loved.Single().Subject.ShouldBe(new RecommendationRowSubject(10, "New Genre"));
    }

    [Fact]
    public void EntriesWithoutIdentities_AreSkipped()
    {
        // arrange
        var entries = new[]
        {
            Entry(1, "No Id Liked", liked: true, watched: true, rating: 9.0m),
            Entry(2, "No Id Unwatched", rating: 9.0m),
            Entry(3, "Has Id 1", liked: true, watched: true, rating: 8.0m),
            Entry(4, "Has Id 2", rating: 7.0m),
            Entry(5, "Has Id 3", rating: 6.0m),
        };
        var identities = new[]
        {
            Identities(3, genres: [Facet(10, "Drama")], directors: [Facet(100, "Dir")], actors: [Facet(200, "Act")]),
            Identities(4, genres: [Facet(10, "Drama")], directors: [Facet(100, "Dir")], actors: [Facet(200, "Act")]),
            Identities(5, genres: [Facet(10, "Drama")], directors: [Facet(100, "Dir")], actors: [Facet(200, "Act")]),
        };

        // act
        var directors = RecommendationRowEntityPools.Director(entries, identities);
        var actors = RecommendationRowEntityPools.Actor(entries, identities);
        var toWatch = RecommendationRowEntityPools.GenreToWatch(entries, identities);
        var loved = RecommendationRowEntityPools.GenreLoved(entries, identities);

        // assert
        ItemIds(directors.Single()).ShouldBe([4, 5, 3]);
        ItemIds(actors.Single()).ShouldBe([4, 5, 3]);
        ItemIds(toWatch.Single()).ShouldBe([4, 5]);
        ItemIds(loved.Single()).ShouldBe([3]);
    }

    [Fact]
    public void GeneratedLibrary_MatchesReferenceImplementationAcrossAllFields()
    {
        // arrange
        var (entries, identities) = GenerateLibrary(seed: 4207);

        // act / assert
        AssertRowsEqual(
            RecommendationRowEntityPools.Director(entries, identities),
            ReferenceRowsForPeople(entries, identities, RecommendationRowKind.Director, r => r.Directors));
        AssertRowsEqual(
            RecommendationRowEntityPools.Actor(entries, identities),
            ReferenceRowsForPeople(entries, identities, RecommendationRowKind.Actor, r => r.Actors));
        AssertRowsEqual(
            RecommendationRowEntityPools.GenreToWatch(entries, identities),
            ReferenceRowsForGenres(entries, identities, RecommendationRowKind.GenreToWatch, RecommendationRowCatalogPools.IsUnwatched));
        AssertRowsEqual(
            RecommendationRowEntityPools.GenreLoved(entries, identities),
            ReferenceRowsForGenres(entries, identities, RecommendationRowKind.GenreLoved, e => e.IsWatched && e.Review.IsLiked));
    }

    private static (List<RecommendationLibraryEntry> Entries, List<RecommendationLibraryEntryIdentities> Identities) GenerateLibrary(int seed)
    {
        var rng = new Random(seed);
        var genres = Enumerable.Range(1, 12).Select(id => Facet(id, $"Genre {id}")).ToArray();
        var people = Enumerable.Range(1, 300).Select(id => Facet(id, id % 15 == 0 ? "Shared Name" : $"Person {id:D3}")).ToArray();
        var entries = new List<RecommendationLibraryEntry>();
        var identities = new List<RecommendationLibraryEntryIdentities>();

        for (var i = 1; i <= 200; i++)
        {
            var entry = CreateRandomEntry(rng, i);
            entries.Add(entry);
            if (i % 19 == 0)
            {
                entries.Add(entry);
            }

            if (i % 17 != 0)
            {
                identities.Add(CreateRandomIdentities(rng, i, genres, people));
            }
        }

        return (entries, identities);
    }

    private static RecommendationLibraryEntry CreateRandomEntry(Random rng, int id)
    {
        var watched = rng.Next(2) == 0;
        var roll = rng.Next(4);
        var review = roll == 0 ? Review.Liked : roll == 1 ? Review.Disliked : Review.None;
        decimal? rating = rng.Next(5) == 0 ? null : Math.Round(4.0m + (decimal)(rng.Next(61) * 0.1), 1);
        return Entry(id, $"Movie {id}", watched: watched, review: review, rating: rating, year: 1970 + rng.Next(56));
    }

    private static RecommendationLibraryEntryIdentities CreateRandomIdentities(
        Random rng,
        int id,
        RecommendationEntityIdentity[] genres,
        RecommendationEntityIdentity[] people)
    {
        var movieGenres = PickWithDuplicates(rng, genres, 1, 4);
        var movieDirectors = PickWithDuplicates(rng, people, 1, 3);
        var movieActors = PickWithDuplicates(rng, people, 1, 5);
        if (id % 13 == 0 && movieDirectors.Length > 0)
        {
            var renamed = movieDirectors[0];
            movieDirectors[0] = new RecommendationEntityIdentity(renamed.Id, $"{renamed.Name} v{id}");
        }

        return Identities(id, movieGenres, movieDirectors, movieActors);
    }

    private static RecommendationEntityIdentity[] PickWithDuplicates(
        Random rng,
        RecommendationEntityIdentity[] pool,
        int minCount,
        int maxCount)
    {
        var count = rng.Next(minCount, maxCount + 1);
        var result = new List<RecommendationEntityIdentity>(count);
        for (var i = 0; i < count; i++)
        {
            var picked = pool[rng.Next(pool.Length)];
            result.Add(picked);
            if (rng.Next(8) == 0)
            {
                result.Add(picked);
            }
        }

        return [.. result];
    }

    private static void AssertRowsEqual(
        IReadOnlyList<RecommendationCandidateRow> actual,
        IReadOnlyList<RecommendationCandidateRow> expected)
    {
        actual.Count.ShouldBe(expected.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            actual[i].Kind.ShouldBe(expected[i].Kind);
            actual[i].Key.ShouldBe(expected[i].Key);
            actual[i].Subject.ShouldBe(expected[i].Subject);
            actual[i].SeeAll.ShouldBe(expected[i].SeeAll);
            actual[i].Items.Count.ShouldBe(expected[i].Items.Count);
            for (var j = 0; j < expected[i].Items.Count; j++)
            {
                actual[i].Items[j].ShouldBe(expected[i].Items[j]);
            }
        }
    }

    private static IReadOnlyList<RecommendationCandidateRow> ReferenceRowsForPeople(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> peopleOf)
    {
        var byMovie = ReferenceIdentitiesByMovie(entries, identities);
        var people = ReferenceSubjectsById(byMovie.Values, peopleOf);
        var rows = new List<RecommendationCandidateRow>();
        foreach (var person in people.Values.OrderBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id))
        {
            var row = BuildReferencePersonRow(entries, byMovie, person, kind, peopleOf);
            if (row is not null)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private static RecommendationCandidateRow? BuildReferencePersonRow(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        RecommendationEntityIdentity person,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> peopleOf)
    {
        var films = entries
            .Where(e => byMovie.TryGetValue(e.Id, out var id) && peopleOf(id).Any(p => p.Id == person.Id))
            .ToList();
        if (films.Count < 3 || !films.Any(e => e.Review.IsLiked))
        {
            return null;
        }

        var items = RecommendationRowPoolOrdering.Itemize(OrderReferencePersonFilms(films)).ToList();
        return items.Count > 0
            ? new RecommendationCandidateRow(kind, new RecommendationRowSubject(person.Id, person.Name), null, items)
            : null;
    }

    private static IEnumerable<RecommendationLibraryEntry> OrderReferencePersonFilms(
        IReadOnlyList<RecommendationLibraryEntry> films) =>
        RecommendationRowPoolOrdering.ByRating(films.Where(RecommendationRowCatalogPools.IsUnwatched))
            .Concat(RecommendationRowPoolOrdering.ByRating(films.Where(e => e.IsWatched && e.Review.IsLiked)))
            .Concat(RecommendationRowPoolOrdering.ByRating(films.Where(e => e.IsWatched && !e.Review.IsLiked && !e.Review.IsDisliked)));

    private static IReadOnlyList<RecommendationCandidateRow> ReferenceRowsForGenres(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntry, bool> include)
    {
        var byMovie = ReferenceIdentitiesByMovie(entries, identities);
        var genres = ReferenceSubjectsById(byMovie.Values, r => r.Genres);
        var rows = new List<RecommendationCandidateRow>();
        foreach (var genre in genres.Values.OrderBy(g => g.Id))
        {
            var row = BuildReferenceGenreRow(entries, byMovie, genre, kind, include);
            if (row is not null)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private static RecommendationCandidateRow? BuildReferenceGenreRow(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyDictionary<MovieId, RecommendationLibraryEntryIdentities> byMovie,
        RecommendationEntityIdentity genre,
        RecommendationRowKind kind,
        Func<RecommendationLibraryEntry, bool> include)
    {
        var pool = RecommendationRowPoolOrdering.ByRating(
            entries.Where(e => include(e)
                && byMovie.TryGetValue(e.Id, out var id)
                && id.Genres.Any(g => g.Id == genre.Id)));
        var items = RecommendationRowPoolOrdering.Itemize(pool).ToList();
        return items.Count > 0
            ? new RecommendationCandidateRow(kind, new RecommendationRowSubject(genre.Id, genre.Name), null, items)
            : null;
    }

    private static Dictionary<MovieId, RecommendationLibraryEntryIdentities> ReferenceIdentitiesByMovie(
        IReadOnlyList<RecommendationLibraryEntry> entries,
        IReadOnlyList<RecommendationLibraryEntryIdentities> identities)
    {
        var entryIds = new HashSet<MovieId>(entries.Select(e => e.Id));
        return identities
            .Where(r => entryIds.Contains(r.MovieId))
            .GroupBy(r => r.MovieId)
            .ToDictionary(g => g.Key, g => g.First());
    }

    private static Dictionary<int, RecommendationEntityIdentity> ReferenceSubjectsById(
        IEnumerable<RecommendationLibraryEntryIdentities> rows,
        Func<RecommendationLibraryEntryIdentities, IReadOnlyList<RecommendationEntityIdentity>> subjectsOf)
    {
        var subjects = new Dictionary<int, RecommendationEntityIdentity>();
        foreach (var row in rows)
        {
            foreach (var subject in subjectsOf(row))
            {
                subjects[subject.Id] = subject;
            }
        }

        return subjects;
    }

    private static int[] ItemIds(RecommendationCandidateRow row) =>
        [.. row.Items.Select(item => item.Movie.Id.Value)];

    private static RecommendationEntityIdentity Facet(int id, string name) => new(id, name);

    private static RecommendationLibraryEntryIdentities Identities(
        int movieId,
        RecommendationEntityIdentity[]? genres = null,
        RecommendationEntityIdentity[]? directors = null,
        RecommendationEntityIdentity[]? actors = null) =>
        new(
            new MovieId(movieId),
            genres ?? [],
            directors ?? [],
            actors ?? []);

    private static RecommendationLibraryEntry Entry(
        int id,
        string title,
        bool watched = false,
        bool liked = false,
        Review? review = null,
        decimal? rating = null,
        int? year = null)
    {
        var resolvedReview = review ?? (liked ? Review.Liked : Review.None);
        var features = new MovieFeatures(
            releaseYear: year is null ? null : new ReleaseYear(year.Value, Now),
            imdbRating: rating is null ? null : new ImdbRating(rating.Value));
        var summary = new MovieSummary(
            new MovieId(id),
            title,
            null,
            year,
            100,
            rating,
            EnrichmentStatus.Enriched,
            false,
            watched,
            resolvedReview);

        return new RecommendationLibraryEntry(features, summary);
    }
}
