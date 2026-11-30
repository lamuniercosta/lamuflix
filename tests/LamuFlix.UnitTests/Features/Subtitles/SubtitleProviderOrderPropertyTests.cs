using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck.Xunit;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleProviderOrderPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool Order_CoversAllProvidersWithFirstOccurrenceFirst(int seed)
    {
        // arrange
        var random = new Random(seed);
        var ids = new[] { "alpha", "beta", "gamma" };
        var providers = (IReadOnlyList<ISubtitleProvider>)[.. ids.Select(id => (ISubtitleProvider)new StubProvider(id))];
        var configurations = ids
            .Select(id => SubtitleProviderConfiguration.Usable(id, StubCapabilities(), TimeSpan.Zero))
            .ToArray();
        var order = BuildOrder(random);

        // act
        var lookup = new SubtitleProviderLookup(
            providers,
            configurations,
            order,
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

        // assert
        var actual = lookup.Providers.Select(provider => provider.ProviderId).ToArray();
        var expectedFirst = order
            .Where(name => !string.IsNullOrWhiteSpace(name) && ids.Contains(name, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var expectedRest = ids.Where(id => !expectedFirst.Contains(id, StringComparer.Ordinal)).ToArray();
        var expected = expectedFirst.Concat(expectedRest).ToArray();
        return actual.SequenceEqual(expected, StringComparer.Ordinal)
            && actual.Distinct(StringComparer.Ordinal).Count() == ids.Length;
    }

    private static IReadOnlyList<string> BuildOrder(Random random)
    {
        var pool = new[] { "alpha", "beta", "gamma", "missing", string.Empty, "  ", "alpha" };
        return [.. Enumerable.Range(0, 1 + random.Next(6)).Select(_ => pool[random.Next(pool.Length)])];
    }

    private static IReadOnlyList<SubtitleSearchInputKind> StubCapabilities() =>
        [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

    private sealed class StubProvider(string providerId) : ISubtitleProvider
    {
        public string ProviderId => providerId;

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities =>
            [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

        public Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown));

        public Task<SubtitleDownload> DownloadAsync(SubtitleCandidate candidate, CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }
}
