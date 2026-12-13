using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Recommendations;

public sealed class RecommendationRowComposerPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_AtMostTenCardsPerRow(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return rows.All(row => row.Items.Count <= 10);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_UniqueIdsWithinRowAndNoDislikedFilm(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return rows.All(row => row.Items.Select(item => item.Movie.Id.Value).Distinct().Count() == row.Items.Count
            && row.Items.All(item => !item.Movie.Review.IsDisliked));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_AtLeastThreeDistinctNewFilmsPerRow(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        var seen = new HashSet<int>();
        foreach (var row in rows)
        {
            var fresh = row.Items.Select(item => item.Movie.Id.Value).Where(id => !seen.Contains(id)).Distinct().Count();
            if (fresh < 3)
            {
                return false;
            }

            foreach (var item in row.Items)
            {
                seen.Add(item.Movie.Id.Value);
            }
        }

        return true;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_RewatchMatchesKindRule(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return rows.All(row => row.Rewatch == ExpectedRewatch(row));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_TicketOrderPreservedInBothPartitions(int[] seeds)
    {
        // arrange
        var (input, byKey) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return OrderPreservedForEveryRow(rows, byKey);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_UnwatchedBeforeWatchedAmongNewFilmsForPartitionedKinds(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        var seen = new HashSet<int>();
        foreach (var row in rows)
        {
            if (IsWatchPartitioned(row.Kind.Name))
            {
                var freshWatched = row.Items
                    .Where(item => !seen.Contains(item.Movie.Id.Value))
                    .Select(item => item.Movie.IsWatched)
                    .ToList();
                if (!WatchedFlagsArePartitioned(freshWatched))
                {
                    return false;
                }
            }

            foreach (var item in row.Items)
            {
                seen.Add(item.Movie.Id.Value);
            }
        }

        return true;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_BecauseCardsCarryScoreOtherKindsEvidenceNull(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return rows.All(row => row.Kind.Equals(RecommendationRowKind.BecauseYouLiked)
            ? row.Items.All(item => item.Score.HasValue)
            : row.Items.All(item => item.Evidence is null));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_MixedPoolsForRecentAndLikedKindsPreserveTheirOwnOrder(int[] seeds)
    {
        // arrange
        var (input, byKey) = BuildFeed(seeds);

        // act
        var rows = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return MixedKindsKeepOrder(rows, byKey, "recent")
            && MixedKindsKeepOrder(rows, byKey, "highestRated")
            && MixedKindsKeepOrder(rows, byKey, "decadeLoved");
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Compose_GeneratedFeed_RepeatCompositionIdentical(int[] seeds)
    {
        // arrange
        var (input, _) = BuildFeed(seeds);

        // act
        var first = RecommendationRowComposer.Compose(input, CancellationToken.None);
        var second = RecommendationRowComposer.Compose(input, CancellationToken.None);

        // assert
        return first.Count == second.Count
            && first.Zip(second).All(pair => pair.First.Key == pair.Second.Key
                && pair.First.Rewatch == pair.Second.Rewatch
                && pair.First.Items.Select(item => item.Movie.Id.Value)
                    .SequenceEqual(pair.Second.Items.Select(item => item.Movie.Id.Value)));
    }

    private static bool ExpectedRewatch(RecommendationComposedRow row)
    {
        if (row.Kind.Equals(RecommendationRowKind.BecauseYouLiked))
        {
            return row.Items.All(item => item.Movie.IsWatched);
        }

        if (row.Kind.Equals(RecommendationRowKind.Director) || row.Kind.Equals(RecommendationRowKind.Actor))
        {
            var watched = row.Items.Count(item => item.Movie.IsWatched);
            return watched * 2 > row.Items.Count;
        }

        return row.Kind.Name is "romcomsLoved" or "genreLoved" or "highestRated" or "decadeLoved";
    }

    private static bool IsWatchPartitioned(string kindName) =>
        kindName is "becauseYouLiked" or "director" or "actor" or "series" or "short"
            or "genreToWatch" or "highlyRated" or "romcomsLoved" or "genreLoved";

    private static bool WatchedFlagsArePartitioned(IReadOnlyList<bool> watchedFlags)
    {
        var watchedSeen = false;
        foreach (var watched in watchedFlags)
        {
            watchedSeen = watchedSeen || watched;
            if (watchedSeen && !watched)
            {
                return false;
            }
        }

        return true;
    }

    private static bool OrderPreservedForEveryRow(
        IReadOnlyList<RecommendationComposedRow> rows,
        IReadOnlyDictionary<string, RecommendationCandidateRow> byKey)
    {
        var seen = new HashSet<int>();
        foreach (var row in rows)
        {
            if (!RowOrderPreserved(row, byKey, seen))
            {
                return false;
            }
        }

        return true;
    }

    private static bool RowOrderPreserved(
        RecommendationComposedRow row,
        IReadOnlyDictionary<string, RecommendationCandidateRow> byKey,
        HashSet<int> seen)
    {
        if (!byKey.TryGetValue(row.Key, out var candidate))
        {
            return false;
        }

        var emitted = row.Items.Select(item => item.Movie.Id.Value).ToList();
        var fresh = emitted.Where(id => !seen.Contains(id)).ToList();
        var repeated = emitted.Where(seen.Contains).ToList();
        var poolOrder = PreparedIds(candidate);
        var preserved = emitted.SequenceEqual(fresh.Concat(repeated))
            && IsSubsequence(fresh, poolOrder)
            && IsSubsequence(repeated, poolOrder);
        foreach (var id in emitted)
        {
            seen.Add(id);
        }

        return preserved;
    }

    private static bool MixedKindsKeepOrder(
        IReadOnlyList<RecommendationComposedRow> rows,
        IReadOnlyDictionary<string, RecommendationCandidateRow> byKey,
        string kindName)
    {
        var seen = new HashSet<int>();
        foreach (var row in rows)
        {
            if (row.Kind.Name == kindName)
            {
                if (!byKey.TryGetValue(row.Key, out var candidate))
                {
                    return false;
                }

                var watchedFlags = candidate.Items
                    .Where(item => !item.Movie.Review.IsDisliked)
                    .Select(item => item.Movie.IsWatched)
                    .Distinct()
                    .Count();
                if (watchedFlags > 1 && !RowOrderPreserved(row, byKey, new HashSet<int>(seen)))
                {
                    return false;
                }
            }

            foreach (var item in row.Items)
            {
                seen.Add(item.Movie.Id.Value);
            }
        }

        return true;
    }

    private static bool IsSubsequence(IReadOnlyList<int> sequence, IReadOnlyList<int> within)
    {
        var index = 0;
        foreach (var value in within)
        {
            if (index < sequence.Count && sequence[index] == value)
            {
                index++;
            }
        }

        return index == sequence.Count;
    }

    private static IReadOnlyList<int> PreparedIds(RecommendationCandidateRow candidate) =>
        [.. candidate.Items
            .Where(item => !item.Movie.Review.IsDisliked)
            .Select(item => item.Movie.Id.Value)
            .Distinct()];

    private static (RecommendationRowFeedInput Input, Dictionary<string, RecommendationCandidateRow> ByKey) BuildFeed(int[] seeds)
    {
        var films = BuildFilms(seeds);
        var input = new RecommendationRowFeedInput
        {
            Series = Candidate(RecommendationRowKind.Series, null, Unwatched(films).Take(6)),
            BecauseYouLiked =
            [
                BecauseCandidate(1001, "Seed A", films, 0),
                BecauseCandidate(1002, "Seed B", films, 3),
                BecauseCandidate(1003, "Seed C", films, 6),
            ],
            Recent = Candidate(RecommendationRowKind.Recent, null, films),
            Short = Candidate(RecommendationRowKind.Short, null, Unwatched(films).Skip(2).Take(5)),
            GenreToWatch =
            [
                Candidate(RecommendationRowKind.GenreToWatch, Subject(10, "Drama"), Unwatched(films.Where(film => GenreId(film) == 10))),
                Candidate(RecommendationRowKind.GenreToWatch, Subject(20, "Comedy"), Unwatched(films.Where(film => GenreId(film) == 20))),
            ],
            HighlyRated = Candidate(RecommendationRowKind.HighlyRated, null, Unwatched(films).Skip(4).Take(5)),
            RomcomsLoved = Candidate(
                RecommendationRowKind.RomcomsLoved,
                null,
                films.Where(film => film.IsWatched && film.Review.IsLiked)),
            GenreLoved =
            [
                Candidate(RecommendationRowKind.GenreLoved, Subject(10, "Drama"), films.Where(film => GenreId(film) == 10 && film.IsWatched && film.Review.IsLiked)),
                Candidate(RecommendationRowKind.GenreLoved, Subject(20, "Comedy"), films.Where(film => GenreId(film) == 20 && film.IsWatched && film.Review.IsLiked)),
            ],
            Entries = [.. films.Select(film => new RecommendationLibraryEntry(new MovieFeatures(), film))],
            Identities = [.. films.Select(IdentitiesFor)],
            Director =
            [
                PersonCandidate(RecommendationRowKind.Director, Subject(100, "Director A"), films.Where(film => DirectorId(film) == 100)),
                PersonCandidate(RecommendationRowKind.Director, Subject(101, "Director B"), films.Where(film => DirectorId(film) == 101)),
            ],
            Actor =
            [
                PersonCandidate(RecommendationRowKind.Actor, Subject(300, "Actor A"), films.Where(film => ActorId(film) == 300)),
                PersonCandidate(RecommendationRowKind.Actor, Subject(301, "Actor B"), films.Where(film => ActorId(film) == 301)),
            ],
            HighestRated = Candidate(RecommendationRowKind.HighestRated, null, films.Where(film => film.Review.IsLiked)),
            DecadeLoved =
            [
                Candidate(RecommendationRowKind.DecadeLoved, Subject(1980, "1980"), films.Where(film => film.ReleaseYear == 1985 && film.Review.IsLiked)),
                Candidate(RecommendationRowKind.DecadeLoved, Subject(1990, "1990"), films.Where(film => film.ReleaseYear == 1994 && film.Review.IsLiked)),
            ],
        };

        return (input, CandidatesByKey(input));
    }

    private static Dictionary<string, RecommendationCandidateRow> CandidatesByKey(RecommendationRowFeedInput input)
    {
        var byKey = new Dictionary<string, RecommendationCandidateRow>();
        void Add(RecommendationCandidateRow? row)
        {
            if (row is not null)
            {
                byKey[row.Key] = row;
            }
        }

        Add(input.Series);
        foreach (var row in input.BecauseYouLiked)
        {
            Add(row);
        }

        Add(input.Recent);
        Add(input.Short);
        foreach (var row in input.GenreToWatch)
        {
            Add(row);
        }

        Add(input.HighlyRated);
        Add(input.RomcomsLoved);
        foreach (var row in input.GenreLoved)
        {
            Add(row);
        }

        foreach (var row in input.Director)
        {
            Add(row);
        }

        foreach (var row in input.Actor)
        {
            Add(row);
        }

        Add(input.HighestRated);
        foreach (var row in input.DecadeLoved)
        {
            Add(row);
        }

        return byKey;
    }

    private static List<MovieSummary> BuildFilms(int[] seeds)
    {
        var count = seeds.Length == 0 ? 14 : 10 + PositiveMod(seeds[0], 15);
        var films = new List<MovieSummary>(count);
        for (var id = 1; id <= count; id++)
        {
            var seed = seeds.Length == 0 ? id * 37 + 11 : seeds[(id - 1) % seeds.Length];
            var disliked = PositiveMod(seed, 13) == 6;
            var liked = !disliked && PositiveMod(seed, 4) == 0;
            var review = disliked ? Review.Disliked : liked ? Review.Liked : Review.None;
            films.Add(new MovieSummary(
                new MovieId(id),
                $"Film {id}",
                null,
                id % 2 == 0 ? 1994 : 1985,
                100,
                8.0m,
                EnrichmentStatus.Enriched,
                false,
                PositiveMod(seed, 3) == 0,
                review));
        }

        return films;
    }

    private static int PositiveMod(int value, int modulus) => ((value % modulus) + modulus) % modulus;

    private static IEnumerable<MovieSummary> Unwatched(IEnumerable<MovieSummary> films) =>
        films.Where(film => !film.IsWatched && !film.Review.IsDisliked);

    private static int GenreId(MovieSummary film) => film.Id.Value % 2 == 0 ? 10 : 20;

    private static int DirectorId(MovieSummary film) => film.Id.Value % 2 == 0 ? 100 : 101;

    private static int ActorId(MovieSummary film) => film.Id.Value % 2 == 0 ? 300 : 301;

    private static RecommendationRowSubject Subject(int id, string name) => new(id, name);

    private static RecommendationCandidateRow Candidate(
        RecommendationRowKind kind,
        RecommendationRowSubject? subject,
        IEnumerable<MovieSummary> films) =>
        new(
            kind,
            subject,
            null,
            [.. films.Select(film => new RecommendationRowItem(film, null, null))]);

    private static RecommendationCandidateRow BecauseCandidate(
        int seedId,
        string title,
        IReadOnlyList<MovieSummary> films,
        int skip)
    {
        var slice = films.Skip(skip).Take(9).ToList();
        var ordered = slice.Where(film => !film.IsWatched).Concat(slice.Where(film => film.IsWatched));
        var items = ordered
            .Select((film, index) => new RecommendationRowItem(film, null, 0.95 - (index * 0.05)))
            .ToList();

        return new RecommendationCandidateRow(
            RecommendationRowKind.BecauseYouLiked,
            new RecommendationRowSubject(seedId, title),
            null,
            items);
    }

    private static RecommendationCandidateRow PersonCandidate(
        RecommendationRowKind kind,
        RecommendationRowSubject subject,
        IEnumerable<MovieSummary> films)
    {
        var mine = films.Where(film => !film.Review.IsDisliked).ToList();
        var ordered = mine
            .Where(film => !film.IsWatched)
            .Concat(mine.Where(film => film.IsWatched && film.Review.IsLiked))
            .Concat(mine.Where(film => film.IsWatched && !film.Review.IsLiked));

        return Candidate(kind, subject, ordered);
    }

    private static RecommendationLibraryEntryIdentities IdentitiesFor(MovieSummary film) =>
        new(
            film.Id,
            [new RecommendationEntityIdentity(GenreId(film), GenreId(film) == 10 ? "Drama" : "Comedy")],
            [new RecommendationEntityIdentity(DirectorId(film), DirectorId(film) == 100 ? "Director A" : "Director B")],
            [new RecommendationEntityIdentity(ActorId(film), ActorId(film) == 300 ? "Actor A" : "Actor B")]);
}
