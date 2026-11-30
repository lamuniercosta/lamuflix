using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LamuFlix.Core.Features.Subtitles;

public sealed record SubtitleCandidateBinding(
    string CandidateId,
    MovieId MovieId,
    string Language,
    SubtitleCandidate Candidate,
    string ReleaseName,
    DateTimeOffset ExpiresAtUtc,
    long IssuedSequence,
    SubtitleQuota LastKnownQuota)
{
    public string ProviderId => Candidate.ProviderId;

    public string FileReference => Candidate.FileReference;
}

public readonly record struct SubtitleCandidateBindingRequest(
    SubtitleCandidate Candidate,
    string ReleaseName,
    SubtitleQuota? LastKnownQuota = null);

public sealed class SubtitleCandidateBinder
{
    private const int TokenByteCount = 16;

    private readonly Dictionary<string, SubtitleCandidateBinding> bindings = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private readonly Random random;
    private readonly TimeProvider timeProvider;
    private readonly Func<TimeSpan> tokenTtl;
    private readonly Func<int> maxEntries;
    private readonly ILogger<SubtitleCandidateBinder> logger;
    private long sequence;

    public SubtitleCandidateBinder(
        TimeProvider timeProvider,
        Random random,
        Func<TimeSpan> tokenTtl,
        Func<int> maxEntries)
        : this(timeProvider, random, tokenTtl, maxEntries, NullLogger<SubtitleCandidateBinder>.Instance)
    {
    }

    public SubtitleCandidateBinder(
        TimeProvider timeProvider,
        Random random,
        Func<TimeSpan> tokenTtl,
        Func<int> maxEntries,
        ILogger<SubtitleCandidateBinder> logger)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(tokenTtl);
        ArgumentNullException.ThrowIfNull(maxEntries);
        ArgumentNullException.ThrowIfNull(logger);

        this.timeProvider = timeProvider;
        this.random = random;
        this.tokenTtl = tokenTtl;
        this.maxEntries = maxEntries;
        this.logger = logger;
    }

    public int Count
    {
        get
        {
            lock (gate)
            {
                return bindings.Count;
            }
        }
    }

    public string Issue(
        MovieId movieId,
        string language,
        SubtitleCandidate candidate,
        string releaseName,
        SubtitleQuota? lastKnownQuota = null)
    {
        ArgumentNullException.ThrowIfNull(movieId);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentNullException.ThrowIfNull(candidate);

        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            PurgeExpired(now);
            EnsureCapacity();

            var candidateId = MintToken();
            bindings[candidateId] = new SubtitleCandidateBinding(
                candidateId,
                movieId,
                language,
                candidate,
                releaseName,
                now.Add(TokenTtl()),
                ++sequence,
                lastKnownQuota ?? SubtitleQuota.Unknown);
            return candidateId;
        }
    }

    public IReadOnlyList<SubtitleCandidateBinding> IssueRankedBatch(
        MovieId movieId,
        string language,
        IReadOnlyList<SubtitleCandidateBindingRequest> rankedRows,
        SubtitleQuota? lastKnownQuota = null)
    {
        ArgumentNullException.ThrowIfNull(movieId);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentNullException.ThrowIfNull(rankedRows);
        foreach (var row in rankedRows)
        {
            ArgumentNullException.ThrowIfNull(row.Candidate);
        }

        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            PurgeExpired(now);

            var limit = Math.Max(1, maxEntries());
            var issueCount = Math.Min(rankedRows.Count, limit);
            var truncatedCount = rankedRows.Count - issueCount;
            if (truncatedCount > 0)
            {
                logger.LogWarning("Subtitle candidate batch truncated {TruncatedCount}", truncatedCount);
            }

            EvictDownTo(limit - issueCount);
            var expiresAt = now.Add(TokenTtl());
            var issued = new List<SubtitleCandidateBinding>(issueCount);
            for (var index = 0; index < issueCount; index++)
            {
                var row = rankedRows[index];
                var candidateId = MintToken();
                var binding = new SubtitleCandidateBinding(
                    candidateId,
                    movieId,
                    language,
                    row.Candidate,
                    row.ReleaseName ?? string.Empty,
                    expiresAt,
                    ++sequence,
                    row.LastKnownQuota ?? lastKnownQuota ?? SubtitleQuota.Unknown);
                bindings[candidateId] = binding;
                issued.Add(binding);
            }

            return issued;
        }
    }

    public bool TryResolve(string? candidateId, MovieId movieId, [NotNullWhen(true)] out SubtitleCandidateBinding? binding)
    {
        ArgumentNullException.ThrowIfNull(movieId);

        binding = null;
        if (string.IsNullOrWhiteSpace(candidateId))
        {
            return false;
        }
        lock (gate)
        {
            if (!bindings.TryGetValue(candidateId.Trim(), out var found))
            {
                return false;
            }

            if (found.ExpiresAtUtc <= timeProvider.GetUtcNow())
            {
                bindings.Remove(found.CandidateId);
                return false;
            }

            if (found.MovieId != movieId)
            {
                return false;
            }

            binding = found;
            return true;
        }
    }

    public bool TryResolve(
        string? candidateId,
        MovieId movieId,
        string providerId,
        [NotNullWhen(true)] out SubtitleCandidateBinding? binding)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        if (!TryResolve(candidateId, movieId, out binding)
            || !string.Equals(binding.ProviderId, providerId, StringComparison.Ordinal))
        {
            binding = null;
            return false;
        }

        return true;
    }

    private TimeSpan TokenTtl()
    {
        var ttl = tokenTtl();
        return ttl > TimeSpan.Zero ? ttl : TimeSpan.Zero;
    }

    private void PurgeExpired(DateTimeOffset now)
    {
        List<string>? expired = null;
        foreach (var entry in bindings.Values)
        {
            if (entry.ExpiresAtUtc <= now)
            {
                (expired ??= []).Add(entry.CandidateId);
            }
        }

        if (expired is null)
        {
            return;
        }

        foreach (var candidateId in expired)
        {
            bindings.Remove(candidateId);
        }
    }

    private void EnsureCapacity()
    {
        var limit = Math.Max(1, maxEntries());
        while (bindings.Count >= limit)
        {
            var victim = FindEvictionVictim();
            if (victim is null)
            {
                return;
            }

            bindings.Remove(victim);
        }
    }

    private void EvictDownTo(int targetCount)
    {
        while (bindings.Count > targetCount)
        {
            var victim = FindEvictionVictim();
            if (victim is null)
            {
                return;
            }

            bindings.Remove(victim);
        }
    }

    private string? FindEvictionVictim()
    {
        SubtitleCandidateBinding? victim = null;
        foreach (var entry in bindings.Values)
        {
            if (victim is null || ExpiresEarlier(entry, victim))
            {
                victim = entry;
            }
        }

        return victim?.CandidateId;
    }

    private static bool ExpiresEarlier(SubtitleCandidateBinding entry, SubtitleCandidateBinding victim) =>
        entry.ExpiresAtUtc < victim.ExpiresAtUtc
            || (entry.ExpiresAtUtc == victim.ExpiresAtUtc && entry.IssuedSequence < victim.IssuedSequence);

    private string MintToken()
    {
        var bytes = new byte[TokenByteCount];
        string token;
        do
        {
            random.NextBytes(bytes);
            token = Convert.ToHexStringLower(bytes);
        }
        while (bindings.ContainsKey(token));

        return token;
    }
}
