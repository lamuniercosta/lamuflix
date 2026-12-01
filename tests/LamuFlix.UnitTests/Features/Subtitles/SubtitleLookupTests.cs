using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleLookupTests
{
    private const string Hash = "a1b2c3d4e5f60718";
    private const long FileSize = 4_000_000_000;
    private const string PrimaryTitle = "Blade Runner";
    private static readonly string[] EnglishThenPortuguese = ["en", "pt-BR"];

    [Fact]
    public async Task FindAsync_HashSearchMatchesAPreferredLanguage_ReturnsItWithoutATitleRequest()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] = [new(1, "en", DownloadCount: 3, MatchesMovieHash: true)],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull();
        selected.FileId.ShouldBe(1);
        provider.Searches.Count.ShouldBe(1);
        provider.Searches[0].MovieHash.ShouldBe(Hash);
        provider.Searches[0].FileSize.ShouldBe(FileSize);
        provider.Searches[0].Title.ShouldBeNull();
        provider.Searches[0].PreferredLanguages.ShouldBe(EnglishThenPortuguese);
    }

    [Fact]
    public async Task FindAsync_HashSearchOffersNoPreferredLanguage_FallsBackToTheTitleSearch()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] = [new(1, "de", DownloadCount: 90, MatchesMovieHash: true)],
            [PrimaryTitle] = [new(2, "pt-BR", DownloadCount: 4, MatchesMovieHash: false)],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull();
        selected.FileId.ShouldBe(2);
        provider.Searches.Count.ShouldBe(2);
        provider.Searches[1].Title.ShouldBe(PrimaryTitle);
        provider.Searches[1].MovieHash.ShouldBeNull();
    }

    [Fact]
    public async Task FindAsync_IneligibleHash_SkipsTheHashSearchAndUsesTheTitle()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [PrimaryTitle] = [new(5, "en", DownloadCount: 1, MatchesMovieHash: false)],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(MovieHash: null, FileSize: 900, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull();
        selected.FileId.ShouldBe(5);
        provider.Searches.Count.ShouldBe(1);
        provider.Searches[0].Title.ShouldBe(PrimaryTitle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task FindAsync_BlankTitle_SkipsTheTitleRequestAndReturnsNoMatch(string? title)
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] = [new(1, "de", DownloadCount: 90, MatchesMovieHash: true)],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, title, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldBeNull();
        provider.Searches.Count.ShouldBe(1);
        provider.Searches.TrueForAll(search => search.Title is null).ShouldBeTrue();
    }

    [Fact]
    public async Task FindAsync_HashMatchAndBlankTitle_StillReturnsTheHashMatch()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] = [new(1, "en", DownloadCount: 2, MatchesMovieHash: true)],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, Title: "  ", EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull();
        selected.FileId.ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_NoCandidatesAnywhere_ReturnsNoMatch()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal));

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldBeNull();
        provider.Searches.Count.ShouldBe(2);
    }

    [Fact]
    public async Task FindAsync_PreferredLanguageTieWithinTheHashSearch_UsesTheDeterministicTieBreak()
    {
        // arrange
        var provider = new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] =
            [
                new(8, "en", DownloadCount: 10, MatchesMovieHash: false),
                new(9, "en", DownloadCount: 10, MatchesMovieHash: true),
            ],
        });

        // act
        var selected = await SubtitleLookup.FindAsync(
            provider,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull();
        selected.FileId.ShouldBe(9);
    }

    [Fact]
    public async Task FindAsync_NullProvider_Throws()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => SubtitleLookup.FindAsync(
            null!,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Fact]
    public async Task FindAsync_NullRequestTerminal_Throws()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => SubtitleLookup.FindAsync(
            new RecordingProvider(new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)),
            null!,
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Fact]
    public async Task FindAsync_ThroughLookup_RoutesOnlyToTheBoundProvider()
    {
        // arrange
        var alpha = new IdentifiedProvider("Alpha", new RecordingProvider([]));
        var betaResults = new Dictionary<string, IReadOnlyList<SubtitleCandidate>>(StringComparer.Ordinal)
        {
            [Hash] = [new(1, "en", DownloadCount: 3, MatchesMovieHash: true)],
        };
        var beta = new IdentifiedProvider("Beta", new RecordingProvider(betaResults));
        var lookup = Lookup(alpha, beta);

        // act
        var selected = await SubtitleLookup.FindAsync(
            lookup,
            "Beta",
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        selected.ShouldNotBeNull().FileId.ShouldBe(1);
        beta.Searches.Count.ShouldBe(1);
        alpha.Searches.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FindAsync_ThroughLookup_UnknownOrUnusableProvider_ThrowsBeforeAnySearch(bool unknown)
    {
        // arrange
        var alpha = new IdentifiedProvider("Alpha", new RecordingProvider([]));
        var beta = new IdentifiedProvider("Beta", new RecordingProvider([]));
        var configuration = unknown
            ? SubtitleProviderConfiguration.Usable("Beta", SubtitleSearchCapabilities.All, TimeSpan.Zero)
            : SubtitleProviderConfiguration.Unsafe("Beta", SubtitleSearchCapabilities.All);
        var lookup = new SubtitleProviderLookup(
            [alpha, beta],
            [SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero), configuration],
            ["Alpha", "Beta"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

        // act
        var act = () => SubtitleLookup.FindAsync(
            lookup,
            unknown ? "Missing" : "Beta",
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        alpha.Searches.Count.ShouldBe(0);
        beta.Searches.Count.ShouldBe(0);
    }

    [Fact]
    public async Task FindAsync_ThroughLookup_NullLookup_Throws()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => SubtitleLookup.FindAsync(
            null!,
            "Beta",
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<ArgumentNullException>(act);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task FindAsync_ThroughLookup_BlankProviderId_Throws(string? providerId)
    {
        // arrange
        var lookup = Lookup(
            new IdentifiedProvider("Alpha", new RecordingProvider([])),
            new IdentifiedProvider("Beta", new RecordingProvider([])));

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => SubtitleLookup.FindAsync(
            lookup,
            providerId!,
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<ArgumentException>(act);
    }

    [Fact]
    public async Task FindAsync_ThroughLookup_UnknownProvider_ReportsMissingOrInvalidSettings()
    {
        // arrange
        var lookup = Lookup(
            new IdentifiedProvider("Alpha", new RecordingProvider([])),
            new IdentifiedProvider("Beta", new RecordingProvider([])));

        // act
        var act = () => SubtitleLookup.FindAsync(
            lookup,
            "Missing",
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            TestContext.Current.CancellationToken);

        // assert
        var missing = await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        missing.Message.ShouldBe("The subtitle provider acquisition settings are missing or invalid.");
    }

    [Fact]
    public async Task FindAsync_ThroughLookup_CancelledReservation_ThrowsBeforeAnySearch()
    {
        // arrange
        var alpha = new IdentifiedProvider("Alpha", new RecordingProvider([]));
        var beta = new IdentifiedProvider("Beta", new RecordingProvider([]));
        var lookup = Lookup(alpha, beta);

        // act
        var act = () => SubtitleLookup.FindAsync(
            lookup,
            "Beta",
            new SubtitleLookupRequest(Hash, FileSize, PrimaryTitle, EnglishThenPortuguese),
            new CancellationToken(canceled: true));

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
        alpha.Searches.Count.ShouldBe(0);
        beta.Searches.Count.ShouldBe(0);
    }

    private static SubtitleProviderLookup Lookup(
        ISubtitleProvider alpha,
        ISubtitleProvider beta) =>
        new(
            [alpha, beta],
            [
                SubtitleProviderConfiguration.Usable("Alpha", SubtitleSearchCapabilities.All, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable("Beta", SubtitleSearchCapabilities.All, TimeSpan.Zero),
            ],
            ["Alpha", "Beta"],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

    private sealed class IdentifiedProvider(string providerId, RecordingProvider inner) : ISubtitleProvider
    {
        public string ProviderId => providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => SubtitleSearchCapabilities.All;

        public List<SubtitleSearch> Searches => inner.Searches;

        public Task<SubtitleSearchResult> SearchAsync(
            SubtitleSearch search,
            CancellationToken cancellationToken) =>
            inner.SearchAsync(search, cancellationToken);

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate candidate,
            CancellationToken cancellationToken) =>
            inner.DownloadAsync(candidate, cancellationToken);
    }

    private sealed class RecordingProvider(Dictionary<string, IReadOnlyList<SubtitleCandidate>> results) : ISubtitleProvider
    {
        public List<SubtitleSearch> Searches { get; } = [];

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
        {
            Searches.Add(search);
            var key = search.MovieHash ?? search.Title ?? string.Empty;
            IReadOnlyList<SubtitleCandidate> candidates =
                results.TryGetValue(key, out var found) ? found : [];
            return Task.FromResult(new SubtitleSearchResult(candidates, SubtitleQuota.Unknown));
        }

        public Task<SubtitleDownload> DownloadAsync(SubtitleCandidate candidate, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }
}
