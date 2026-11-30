using System;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleCandidateBindingPropertyTests
{
    private static readonly MovieId Movie = new(7);

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool RankedBatch_IsBoundedAndProviderBound(int capacitySeed, int rowCountSeed, int randomSeed)
    {
        // arrange
        var capacity = (capacitySeed & int.MaxValue) % 8 + 1;
        var rowCount = (rowCountSeed & int.MaxValue) % 13;
        var binder = new SubtitleCandidateBinder(
            TimeProvider.System,
            new Random(randomSeed),
            () => TimeSpan.FromMinutes(5),
            () => capacity);
        var rows = Enumerable.Range(0, rowCount)
            .Select(index => new SubtitleCandidateBindingRequest(
                new SubtitleCandidate(index, "en", index, false, $"release-{index}")
                {
                    ProviderId = index % 2 == 0 ? "Alpha" : "Beta",
                    FileReference = $"file-reference-{index}",
                },
                $"release-{index}"))
            .ToArray();

        // act
        var issued = binder.IssueRankedBatch(Movie, "en", rows);

        // assert
        return issued.Count == Math.Min(rowCount, capacity)
            && binder.Count <= capacity
            && issued.All(binding =>
                binder.TryResolve(binding.CandidateId, Movie, binding.ProviderId, out var resolved)
                && resolved is not null
                && resolved.Language == "en"
                && resolved.FileReference == binding.FileReference
                && string.Equals(resolved.ProviderId, binding.ProviderId, StringComparison.Ordinal));
    }
}
