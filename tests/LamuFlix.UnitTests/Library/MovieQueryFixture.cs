using System.Collections.Immutable;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;

namespace LamuFlix.UnitTests.Library;

public static class MovieQueryFixture
{
    public static Arbitrary<MovieQuery> Queries() => Arb.From(Generator());

    public static Arbitrary<MovieQuery> RatingQueries() =>
        Arb.From(RatingGen().Select(rating => FixedBase() with { Rating = rating }));

    public static Arbitrary<MovieQuery> ScalarQueries() =>
        Arb.From(
            from text in TextGen()
            from genres in IdList()
            from actors in IdList()
            from directorId in DirectorIdGen()
            from statuses in StatusGen()
            from watchlist in Gen.Elements<bool?>(null, true, false)
            from folderCollection in FolderCollectionGen()
            from sort in Gen.Elements(MovieSort.List.ToArray())
            from direction in Gen.Elements(SortDirection.List.ToArray())
            from number in Gen.Choose(1, 8)
            from size in Gen.Choose(1, 100)
            select FixedBase() with
            {
                Text = text,
                GenreIds = genres,
                ActorIds = actors,
                DirectorId = directorId,
                Statuses = statuses,
                InWatchlist = watchlist,
                FolderCollection = folderCollection,
                Sort = sort,
                Direction = direction,
                Page = new Page(number, size),
            });

    public static Arbitrary<MovieQuery> DirectorQueries() =>
        Arb.From(
            from directorId in DirectorIdGen()
            select FixedBase() with { DirectorId = directorId });

    public static Arbitrary<MovieQuery> RangeQueries() =>
        Arb.From(
            from runtime in RuntimeGen()
            from year in YearGen()
            select FixedBase() with { Runtime = runtime, Year = year });

    private static MovieQuery FixedBase() =>
        new()
        {
            Sort = MovieSort.Title,
            Direction = SortDirection.Ascending,
            Page = new Page(1, 20),
            Statuses = [EnrichmentStatus.Pending],
        };

    private static Gen<MovieQuery> Generator() =>
        from text in TextGen()
        from genres in IdList()
        from actors in IdList()
        from directorId in DirectorIdGen()
        from runtime in RuntimeGen()
        from year in YearGen()
        from rating in RatingGen()
        from statuses in StatusGen()
        from watchlist in Gen.Elements<bool?>(null, true, false)
        from folderCollection in FolderCollectionGen()
        from sort in Gen.Elements(MovieSort.List.ToArray())
        from direction in Gen.Elements(SortDirection.List.ToArray())
        from number in Gen.Choose(1, 8)
        from size in Gen.Choose(1, 100)
        select new MovieQuery
        {
            Text = text,
            GenreIds = genres,
            ActorIds = actors,
            DirectorId = directorId,
            Runtime = runtime,
            Year = year,
            Rating = rating,
            Statuses = statuses,
            InWatchlist = watchlist,
            FolderCollection = folderCollection,
            Sort = sort,
            Direction = direction,
            Page = new Page(number, size),
        };

    private static Gen<string?> FolderCollectionGen() =>
        Gen.Elements(null, "007 James Bond Collection", "Dune Collection");

    private static Gen<string?> TextGen() =>
        Gen.Elements(null, string.Empty, "matrix", "a&b", "x=y", "q \"z", "a b", "ü&=");

    private static Gen<int?> DirectorIdGen() =>
        Gen.Choose(int.MinValue, int.MaxValue).Select(value => (int?)value);

    private static Gen<ImmutableArray<int>> IdList() =>
        Gen.Choose(0, 4).SelectMany(count =>
            Gen.ListOf(Gen.Choose(1, 30), count).Select(values => values.ToImmutableArray()));

    private static Gen<ImmutableArray<EnrichmentStatus>> StatusGen() =>
        Gen.Choose(0, EnrichmentStatus.List.Count).SelectMany(count =>
            Gen.Shuffle(EnrichmentStatus.List.ToArray())
                .Select(values => values.Take(count).ToImmutableArray()));

    private static Gen<RuntimeRange?> RuntimeGen()
    {
        var absentOrEmpty = Gen.Elements(
            null,
            new RuntimeRange(null, null, false),
            new RuntimeRange(null, null, true));
        var bounded =
            from min in Gen.Choose(0, 120)
            from span in Gen.Choose(0, 60)
            from include in Gen.Elements(true, false)
            from shape in Gen.Choose(0, 2)
            select shape switch
            {
                0 => new RuntimeRange(min, null, include),
                1 => new RuntimeRange(null, min + span, include),
                _ => new RuntimeRange(min, min + span, include),
            };
        return Gen.OneOf(absentOrEmpty, bounded);
    }

    private static Gen<YearRange?> YearGen()
    {
        var absentOrEmpty = Gen.Elements(null, new YearRange(null, null));
        var bounded =
            from min in Gen.Choose(1900, 2020)
            from span in Gen.Choose(0, 10)
            from shape in Gen.Choose(0, 2)
            select shape switch
            {
                0 => new YearRange(min, null),
                1 => new YearRange(null, min + span),
                _ => new YearRange(min, min + span),
            };
        return Gen.OneOf(absentOrEmpty, bounded);
    }

    private static Gen<RatingRange?> RatingGen()
    {
        var absentOrEmpty = Gen.Elements(null, new RatingRange(null, null));
        var bounded =
            from minTenths in Gen.Choose(0, 100)
            from maxTenths in Gen.Choose(minTenths, 100)
            from shape in Gen.Choose(0, 2)
            select shape switch
            {
                0 => new RatingRange(minTenths / 10m, null),
                1 => new RatingRange(null, maxTenths / 10m),
                _ => new RatingRange(minTenths / 10m, maxTenths / 10m),
            };
        return Gen.OneOf(absentOrEmpty, bounded);
    }
}