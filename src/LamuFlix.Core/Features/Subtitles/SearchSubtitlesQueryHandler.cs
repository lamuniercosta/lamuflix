using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Features.Subtitles;

public sealed class SearchSubtitlesQueryHandler(
    IMovieCatalog catalog,
    IMediaLibraryScanner scanner,
    ILibraryFileReader reader,
    ISubtitleProvider provider,
    SubtitleCandidateBinder binder,
    IOptions<SubtitlesOptions> subtitlesOptions,
    IOptions<SubtitleProviderOptions> providerOptions,
    SubtitleLinkHostRefusals refusals,
    SubtitleProviderLookup? lookup = null,
    TimeProvider? timeProvider = null)
    : IQueryHandler<SearchSubtitlesQuery, SearchSubtitlesResult>
{
    public async Task<SearchSubtitlesResult> HandleAsync(
        SearchSubtitlesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        SubtitleDiagnostics.TagMovie(query.Id);
        using var activity = SubtitleTelemetry.StartProviderLookup();
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await SearchAsync(query, cancellationToken);
            query.Progress?.Complete();
            SubtitleTelemetry.Complete(
                activity,
                query.Id,
                TelemetryConstants.SucceededOutcome,
                Stopwatch.GetElapsedTime(started));
            return result;
        }
        catch (Exception exception)
        {
            SubtitleDiagnostics.TagFailure(exception);
            SubtitleTelemetry.Fail(activity, query.Id, exception);
            query.Progress?.Complete(exception);
            throw;
        }
    }

    private async Task<SearchSubtitlesResult> SearchAsync(
        SearchSubtitlesQuery query,
        CancellationToken cancellationToken)
    {
        var language = ResolveLanguage(query.Language);
        var target = await ResolveTargetAsync(query.Id, cancellationToken);
        EnsureRequestInputs();
        var hash = await MovieHashReader.ReadAsync(reader, target.PrimaryFile, cancellationToken);
        var registrations = ResolveRegistrations();

        if (registrations.Count == 0 || registrations.All(registration => !registration.Availability.IsUsable))
        {
            throw NoUsableProvider(registrations);
        }

        ReportPrepared(query, registrations);

        var clock = timeProvider ?? TimeProvider.System;
        if (SingleLegacyRegistration(registrations, query) is { } legacyRegistration)
        {
            var legacy = await SearchLegacyAsync(
                query.Id, legacyRegistration, registrations, target, hash, language.Code, clock, cancellationToken);
            return WithAllProviderOutcomes(legacy, registrations);
        }

        var settlements = await Task.WhenAll(registrations.Select(async registration =>
        {
            var settlement = await SearchRegistrationAsync(
                registration, target, hash, language.Code, clock, cancellationToken, settleErrors: true);
            ReportSettlement(query, settlement, query.Id, target, language.Code);
            return settlement;
        }));
        return BuildResult(query.Id, target, language.Code, registrations, settlements);
    }

    private void ReportPrepared(
        SearchSubtitlesQuery query,
        IReadOnlyList<SubtitleProviderRegistration> registrations)
    {
        if (query.Progress is null)
        {
            return;
        }

        var permitsDownload = registrations.Any(registration => registration.Availability.IsUsable);
        var downloadEnabled = subtitlesOptions.Value.SaveEnabled && permitsDownload;
        query.Progress.ReportPrepared(
            registrations.Count,
            downloadEnabled,
            downloadEnabled ? string.Empty : SubtitleProblemReasons.ReadOnlyLibrary);
    }

    private void ReportSettlement(
        SearchSubtitlesQuery query,
        ProviderSettlement settlement,
        MovieId movieId,
        SubtitlePreparationTarget target,
        string languageCode)
    {
        if (query.Progress is null)
        {
            return;
        }

        var candidates = Rank(movieId, [settlement], target, languageCode);
        query.Progress.Report(new SubtitleSearchSettlement(settlement.Outcome, candidates));
    }

    private static string VideoStem(string primaryFileName) => Path.GetFileNameWithoutExtension(primaryFileName);

    private static SubtitleLanguage ResolveLanguage(string? requested) =>
        SupportedSubtitleLanguages.TryResolve(requested, out var language)
            ? language
            : throw new SubtitleRequestRejectedException(
                "The requested subtitle language is not a supported language code.");

    private async Task<SubtitlePreparationTarget> ResolveTargetAsync(
        MovieId movieId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await SubtitlePreparationTarget.ResolveAsync(catalog, scanner, reader, movieId, cancellationToken);
        }
        catch (NotFoundException exception)
        {
            throw new SubtitleMovieNotFoundException("The movie is not present in the library.", exception);
        }
    }

    private void EnsureRequestInputs()
    {
        if (refusals.TryGetRefused(out var host))
        {
            throw new SubtitleProviderNotConfiguredException(
                $"The subtitle provider served a download link from host '{host}', which {SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)} does not allow. Fix the setting and restart the API.");
        }
    }

    private IReadOnlyList<SubtitleProviderRegistration> ResolveRegistrations()
    {
        if (lookup is not null)
        {
            return lookup.Providers;
        }

        var options = ReadLegacyOptions();
        return [BuildLegacyRegistration(options)];
    }

    private SubtitleProviderOptions ReadLegacyOptions()
    {
        try
        {
            return providerOptions.Value;
        }
        catch (OptionsValidationException exception)
        {
            var failure = new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.",
                exception);
            Attach(failure, [ClassifyOffline(ProviderId(), options: null)]);
            throw failure;
        }
    }

    private SubtitleProviderRegistration BuildLegacyRegistration(SubtitleProviderOptions options)
    {
        var configured = IsConfigured(options);
        var state = configured ? SubtitleProviderState.Ok : SubtitleProviderState.Off;
        var reason = configured ? SubtitleProviderReason.Ok : SubtitleProviderReason.ProviderNotConfigured;
        return new SubtitleProviderRegistration(
            provider,
            new SubtitleProviderAvailability(
                ProviderId(),
                Enabled: true,
                configured,
                UnsafeBaseUrl: false,
                provider.DeclaredCapabilities.Count == 0
                    ? SubtitleSearchCapabilities.All
                    : provider.DeclaredCapabilities,
                options.MinimumRequestGap < TimeSpan.Zero ? TimeSpan.Zero : options.MinimumRequestGap,
                options.RequestTimeout,
                state,
                reason),
            timeProvider ?? TimeProvider.System);
    }

    private string ProviderId() =>
        string.IsNullOrWhiteSpace(provider.ProviderId)
            ? OpenSubtitlesProviderId
            : provider.ProviderId;

    private const string OpenSubtitlesProviderId = "OpenSubtitles";

    private static bool IsConfigured(SubtitleProviderOptions options) =>
        HasIdentity(options) && HasValidLimits(options);

    private static bool HasIdentity(SubtitleProviderOptions options) =>
        !string.IsNullOrWhiteSpace(options.ApiKey)
        && !string.IsNullOrWhiteSpace(options.UserAgent)
        && !string.IsNullOrWhiteSpace(options.BaseUrl)
        && options.DownloadAllowedHosts.Length > 0;

    private static bool HasValidLimits(SubtitleProviderOptions options) =>
        options.MaxDownloadBytes > 0
        && options.RequestTimeout > TimeSpan.Zero
        && options.MinimumRequestGap >= TimeSpan.Zero;

    private static SubtitleProviderOutcome ClassifyOffline(
        string providerId,
        SubtitleProviderOptions? options)
    {
        if (options is { Enabled: false })
        {
            return new SubtitleProviderOutcome(providerId, SubtitleProviderState.Off, SubtitleProviderReason.Off);
        }

        if (options is not null
            && Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var parsed)
            && !parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && !options.AllowPlainHttp)
        {
            return new SubtitleProviderOutcome(
                providerId, SubtitleProviderState.Unusable, SubtitleProviderReason.UnsafeBaseUrl);
        }

        return new SubtitleProviderOutcome(
            providerId, SubtitleProviderState.Off, SubtitleProviderReason.ProviderNotConfigured);
    }

    private static SubtitleProviderNotConfiguredException NoUsableProvider(
        IReadOnlyList<SubtitleProviderRegistration> registrations)
    {
        var rows = registrations.Select(PreSettled).ToArray();
        var failure = new SubtitleProviderNotConfiguredException(
            "The subtitle provider acquisition settings are missing or invalid.");
        Attach(failure, rows);
        return failure;
    }

    private static void Attach(
        Exception exception,
        IReadOnlyList<SubtitleProviderOutcome> outcomes) =>
        SubtitleProviderOutcomeCarrier.Attach(exception, outcomes);

    private static SubtitleProviderRegistration? SingleLegacyRegistration(
        IReadOnlyList<SubtitleProviderRegistration> registrations,
        SearchSubtitlesQuery query)
    {
        if (query.Progress is not null)
        {
            return null;
        }

        var usable = registrations.Where(static registration => registration.Availability.IsUsable).ToArray();
        if (usable.Length != 1)
        {
            return null;
        }

        if (registrations.Count == 1)
        {
            return usable[0];
        }

        if (registrations.Any(static registration => !registration.Availability.Configured))
        {
            return usable[0];
        }

        return null;
    }

    private async Task<SearchSubtitlesResult> SearchLegacyAsync(
        MovieId movieId,
        SubtitleProviderRegistration registration,
        IReadOnlyList<SubtitleProviderRegistration> registrations,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        string languageCode,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        try
        {
            var settlement = await SearchRegistrationAsync(
                registration, target, hash, languageCode, clock, cancellationToken, settleErrors: false);
            return BuildResult(movieId, target, languageCode, [registration], [settlement]);
        }
        catch (Exception exception) when (IsProviderFailure(exception))
        {
            var outcome = FailureOutcome(registration.ProviderId, exception);
            var outcomes = registrations
                .Select(candidate => ReferenceEquals(candidate, registration) ? outcome : PreSettled(candidate))
                .ToArray();
            Attach(exception, outcomes);
            Observe(registration.ProviderId, outcome);
            throw;
        }
    }

    private static bool IsProviderFailure(Exception exception) =>
        exception is SubtitleSearchRateLimitedException
            or SubtitleQuotaExceededException
            or SubtitleProviderTimeoutException
            or SubtitleProviderFailureException
            or IOException
            or HttpRequestException;

    private static SubtitleProviderOutcome FailureOutcome(string providerId, Exception exception) =>
        exception switch
        {
            SubtitleSearchRateLimitedException or SubtitleQuotaExceededException =>
                new SubtitleProviderOutcome(
                    providerId, SubtitleProviderState.Quota, SubtitleProviderReason.SearchRateLimited),
            SubtitleProviderTimeoutException =>
                new SubtitleProviderOutcome(
                    providerId, SubtitleProviderState.Timeout, SubtitleProviderReason.ProviderTimeout),
            _ => new SubtitleProviderOutcome(
                providerId, SubtitleProviderState.Failed, SubtitleProviderReason.ProviderUnavailable),
        };

    private SearchSubtitlesResult WithAllProviderOutcomes(
        SearchSubtitlesResult result,
        IReadOnlyList<SubtitleProviderRegistration> registrations)
    {
        var byId = result.ProviderOutcomes.ToDictionary(outcome => outcome.ProviderId, StringComparer.Ordinal);
        var outcomes = registrations.Select(registration =>
        {
            if (byId.TryGetValue(registration.ProviderId, out var outcome))
            {
                return outcome;
            }

            var preSettled = PreSettled(registration);
            Observe(registration.ProviderId, preSettled);
            return preSettled;
        }).ToArray();
        return result with { ProviderOutcomes = outcomes };
    }

    private static SubtitleProviderOutcome PreSettled(SubtitleProviderRegistration registration) =>
        new(
            registration.ProviderId,
            registration.Availability.State,
            registration.Availability.Reason);

    private void Observe(string providerId, SubtitleProviderOutcome outcome) => lookup?.Observe(providerId, outcome);

    private async Task<ProviderSettlement> SearchRegistrationAsync(
        SubtitleProviderRegistration registration,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        string languageCode,
        TimeProvider clock,
        CancellationToken cancellationToken,
        bool settleErrors)
    {
        if (!registration.Availability.IsUsable)
        {
            var preSettled = PreSettled(registration);
            Observe(registration.ProviderId, preSettled);
            return new ProviderSettlement(preSettled, [], SubtitleQuota.Unknown);
        }

        try
        {
            return await SearchWithTimeoutAsync(
                registration, target, hash, languageCode, clock, cancellationToken, settleErrors);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SettleFailure(registration, new SubtitleProviderTimeoutException(), settleErrors);
        }
    }

    private async Task<ProviderSettlement> SearchWithTimeoutAsync(
        SubtitleProviderRegistration registration,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        string languageCode,
        TimeProvider clock,
        CancellationToken cancellationToken,
        bool settleErrors)
    {
        using var timeout = NewTimeout(registration.Availability.RequestTimeout, clock);
        using var linked = timeout is null
            ? null
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var settlement = await SearchInputsAsync(
            registration,
            target,
            hash,
            languageCode,
            linked?.Token ?? cancellationToken,
            cancellationToken);
        Observe(registration.ProviderId, settlement.Outcome);
        ThrowIfLegacyFailure(settlement, settleErrors);
        return settlement;
    }

    private static void ThrowIfLegacyFailure(ProviderSettlement settlement, bool settleErrors)
    {
        if (!settleErrors && settlement.Failure is { } failure && settlement.Candidates.Count == 0)
        {
            throw failure;
        }
    }

    private static CancellationTokenSource? NewTimeout(TimeSpan timeout, TimeProvider clock) =>
        timeout > TimeSpan.Zero ? new CancellationTokenSource(timeout, clock) : null;

    private ProviderSettlement SettleFailure(
        SubtitleProviderRegistration registration,
        Exception exception,
        bool settleErrors)
    {
        var outcome = FailureOutcome(registration.ProviderId, exception);
        Observe(registration.ProviderId, outcome);
        if (!settleErrors)
        {
            throw exception;
        }

        return new ProviderSettlement(outcome, [], SubtitleQuota.Unknown);
    }

    private static async Task<ProviderSettlement> SearchInputsAsync(
        SubtitleProviderRegistration registration,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        string languageCode,
        CancellationToken stepToken,
        CancellationToken callerToken)
    {
        var exact = BuildExactInput(registration.Availability.Capabilities, hash, target.Year);
        var broad = BuildBroadInputs(registration.Availability.Capabilities, target, hash);
        if (exact is null && broad.Count == 0)
        {
            return NoInputSettlement(registration);
        }

        var collected = new List<SubtitleCandidate>();
        var failures = new List<ProviderFailure>();
        var (exactSettlement, quota) = await RunExactStageAsync(
            registration, exact, languageCode, stepToken, callerToken, collected, failures);
        if (exactSettlement is { } settled)
        {
            return settled;
        }

        var (broadSettlement, broadQuota) = await RunBroadStageAsync(
            registration, broad, languageCode, stepToken, callerToken, collected, failures, quota);
        return broadSettlement ?? SettleOutcome(registration, collected, failures, broadQuota);
    }

    private static ProviderSettlement NoInputSettlement(SubtitleProviderRegistration registration) =>
        new(
            new SubtitleProviderOutcome(
                registration.ProviderId, SubtitleProviderState.Failed, SubtitleProviderReason.NoSearchInput),
            [],
            SubtitleQuota.Unknown);

    private static bool ApplyStep(
        SearchStepOutcome step,
        List<SubtitleCandidate> collected,
        List<ProviderFailure> failures,
        ref SubtitleQuota quota)
    {
        if (step.Failure is { } failure)
        {
            failures.Add(failure);
            return step.Stop;
        }

        quota = step.Quota;
        collected.AddRange(step.Candidates);
        return step.Stop;
    }

    private static async Task<(ProviderSettlement? Settlement, SubtitleQuota Quota)> RunExactStageAsync(
        SubtitleProviderRegistration registration,
        SearchInput? exact,
        string languageCode,
        CancellationToken stepToken,
        CancellationToken callerToken,
        List<SubtitleCandidate> collected,
        List<ProviderFailure> failures)
    {
        if (exact is not { } exactInput)
        {
            return (null, SubtitleQuota.Unknown);
        }

        var quota = SubtitleQuota.Unknown;
        var exactStep = await RunStepGuardedAsync(registration, exactInput, languageCode, stepToken, callerToken);
        if (exactStep.Terminal is { } exactTerminal)
        {
            return (TerminalSettlement(exactTerminal, collected), quota);
        }

        if (ApplyStep(exactStep, collected, failures, ref quota))
        {
            return (SettleOutcome(registration, collected, failures, quota), quota);
        }

        return (null, quota);
    }

    private static async Task<(ProviderSettlement? Settlement, SubtitleQuota Quota)> RunBroadStageAsync(
        SubtitleProviderRegistration registration,
        IReadOnlyList<SearchInput> broad,
        string languageCode,
        CancellationToken stepToken,
        CancellationToken callerToken,
        List<SubtitleCandidate> collected,
        List<ProviderFailure> failures,
        SubtitleQuota quota)
    {
        foreach (var input in broad)
        {
            var broadStep = await RunStepGuardedAsync(registration, input, languageCode, stepToken, callerToken);
            if (broadStep.Terminal is { } broadTerminal)
            {
                return (TerminalSettlement(broadTerminal, collected), quota);
            }

            var stop = ApplyStep(broadStep, collected, failures, ref quota);
            if (stop || broadStep.Candidates.Count > 0)
            {
                break;
            }
        }

        return (null, quota);
    }

    private static async Task<SearchStepOutcome> RunStepGuardedAsync(
        SubtitleProviderRegistration registration,
        SearchInput input,
        string languageCode,
        CancellationToken stepToken,
        CancellationToken callerToken)
    {
        try
        {
            var step = await RunStepAsync(registration, input, languageCode, stepToken);
            return new SearchStepOutcome(step.Candidates, step.Quota, step.Terminal, Failure: null, Stop: false);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            var timeout = new SubtitleProviderTimeoutException();
            return new SearchStepOutcome(
                [],
                SubtitleQuota.Unknown,
                Terminal: null,
                new ProviderFailure(FailureOutcome(registration.ProviderId, timeout), timeout),
                Stop: true);
        }
        catch (Exception exception) when (IsProviderFailure(exception))
        {
            return new SearchStepOutcome(
                [],
                SubtitleQuota.Unknown,
                Terminal: null,
                new ProviderFailure(FailureOutcome(registration.ProviderId, exception), exception),
                Stop: IsBlockingFailure(exception));
        }
    }

    private static bool IsBlockingFailure(Exception exception) =>
        exception is SubtitleSearchRateLimitedException or SubtitleQuotaExceededException;

    private static ProviderSettlement TerminalSettlement(
        SubtitleProviderOutcome terminal,
        IReadOnlyList<SubtitleCandidate> collected) =>
        new(terminal, Deduplicate(collected), SubtitleQuota.Unknown);

    private static ProviderSettlement SettleOutcome(
        SubtitleProviderRegistration registration,
        IReadOnlyList<SubtitleCandidate> collected,
        IReadOnlyList<ProviderFailure> failures,
        SubtitleQuota quota)
    {
        var merged = Deduplicate(collected);
        if (failures.Count == 0)
        {
            return SettleSuccess(
                registration,
                merged,
                quota,
                merged.Count > 0 ? SubtitleProviderReason.Ok : SubtitleProviderReason.Empty);
        }

        var selected = SelectFailure(failures);
        return new ProviderSettlement(selected.Outcome, merged, SubtitleQuota.Unknown, selected.Exception);
    }

    private static ProviderFailure SelectFailure(IReadOnlyList<ProviderFailure> failures) =>
        LatestOfClass(failures, SubtitleProviderState.Quota)
        ?? LatestOfClass(failures, SubtitleProviderState.Timeout)
        ?? failures[^1];

    private static ProviderFailure? LatestOfClass(
        IReadOnlyList<ProviderFailure> failures,
        SubtitleProviderState state)
    {
        for (var index = failures.Count - 1; index >= 0; index--)
        {
            if (failures[index].Outcome.State == state)
            {
                return failures[index];
            }
        }

        return null;
    }

    private static async Task<SearchStep> RunStepAsync(
        SubtitleProviderRegistration registration,
        SearchInput input,
        string languageCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await registration.ReserveAsync(cancellationToken);
        var result = await SendSearchAsync(registration, input, languageCode, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = LanguageValidCandidates(result.Candidates, registration.ProviderId, languageCode);
        return new SearchStep(
            candidates,
            result.Quota,
            candidates.Count == 0 ? TerminalOutcome(registration, result) : null);
    }

    private const string SubDlProviderId = "SubDL";

    private static SubtitleProviderOutcome? TerminalOutcome(
        SubtitleProviderRegistration registration,
        SubtitleSearchResult result)
    {
        if (!string.Equals(registration.ProviderId, SubDlProviderId, StringComparison.Ordinal))
        {
            return null;
        }

        var terminal = result.ProviderOutcomes.FirstOrDefault(outcome =>
            string.Equals(outcome.ProviderId, registration.ProviderId, StringComparison.Ordinal)
            && outcome.State == SubtitleProviderState.Ok
            && outcome.Reason is SubtitleProviderReason.Ok or SubtitleProviderReason.LanguageNotOffered);
        return terminal is null
            ? null
            : new SubtitleProviderOutcome(
                registration.ProviderId,
                SubtitleProviderState.Ok,
                terminal.Reason,
                SubtitleQuota.Unknown);
    }

    private static SearchInput? BuildExactInput(
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        MovieHashLookup hash,
        int? year) =>
        capabilities.Contains(SubtitleSearchInputKind.MovieHash) && !string.IsNullOrWhiteSpace(hash.MovieHash)
            ? new SearchInput(hash.MovieHash, hash.FileLength, null, null, null, year)
            : null;

    private static IReadOnlyList<SearchInput> BuildBroadInputs(
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        SubtitlePreparationTarget target,
        MovieHashLookup hash)
    {
        var inputs = new List<SearchInput>(3);
        TryAddImdb(inputs, capabilities, target, hash, target.Year);
        TryAddTmdb(inputs, capabilities, target, hash, target.Year);
        TryAddTitle(inputs, capabilities, target, hash, target.Year);
        return inputs;
    }

    private static void TryAddImdb(
        List<SearchInput> inputs,
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        int? year)
    {
        if (capabilities.Contains(SubtitleSearchInputKind.ImdbId)
            && !string.IsNullOrWhiteSpace(target.ImdbId))
        {
            inputs.Add(new SearchInput(null, hash.FileLength, null, target.ImdbId, null, year));
        }
    }

    private static void TryAddTmdb(
        List<SearchInput> inputs,
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        int? year)
    {
        if (capabilities.Contains(SubtitleSearchInputKind.TmdbId) && target.TmdbId is > 0)
        {
            inputs.Add(new SearchInput(null, hash.FileLength, null, null, target.TmdbId, year));
        }
    }

    private static void TryAddTitle(
        List<SearchInput> inputs,
        IReadOnlyList<SubtitleSearchInputKind> capabilities,
        SubtitlePreparationTarget target,
        MovieHashLookup hash,
        int? year)
    {
        if (capabilities.Contains(SubtitleSearchInputKind.TitleAndYear)
            && !string.IsNullOrWhiteSpace(target.Title))
        {
            inputs.Add(new SearchInput(null, hash.FileLength, target.Title, null, null, year));
        }
    }

    private static async Task<SubtitleSearchResult> SendSearchAsync(
        SubtitleProviderRegistration registration,
        SearchInput input,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var search = new SubtitleSearch(
            input.MovieHash,
            input.FileSize,
            input.Title,
            [languageCode])
        {
            ProviderId = registration.ProviderId,
            Capabilities = registration.Availability.Capabilities,
            ImdbId = input.ImdbId,
            TmdbId = input.TmdbId,
            Year = input.Year,
        };

        try
        {
            return await registration.Provider.SearchAsync(search, cancellationToken);
        }
        catch (SubtitleQuotaExceededException exception)
        {
            throw new SubtitleSearchRateLimitedException(exception.RetryAfter);
        }
    }

    private static IReadOnlyList<SubtitleCandidate> LanguageValidCandidates(
        IReadOnlyList<SubtitleCandidate> candidates,
        string providerId,
        string languageCode) =>
        [.. candidates
            .Select(candidate => candidate with
            {
                ProviderId = string.IsNullOrWhiteSpace(candidate.ProviderId) ? providerId : candidate.ProviderId,
            })
            .Where(candidate => IsSearchedLanguage(candidate.Language, languageCode))];

    private static IReadOnlyList<SubtitleCandidate> Deduplicate(IReadOnlyList<SubtitleCandidate> candidates)
    {
        var merged = new List<SubtitleCandidate>(candidates.Count);
        var indexByIdentity = new Dictionary<(string ProviderId, long FileId), int>();
        foreach (var candidate in candidates)
        {
            var identity = (candidate.ProviderId, candidate.FileId);
            if (!indexByIdentity.TryGetValue(identity, out var existing))
            {
                indexByIdentity[identity] = merged.Count;
                merged.Add(candidate);
                continue;
            }

            var kept = merged[existing];
            if (kept.ExplicitHashMatch != true && candidate.ExplicitHashMatch == true)
            {
                merged[existing] = kept with { ExplicitHashMatch = true };
            }
        }

        return merged;
    }

    private static ProviderSettlement SettleSuccess(
        SubtitleProviderRegistration registration,
        IReadOnlyList<SubtitleCandidate> candidates,
        SubtitleQuota quota,
        SubtitleProviderReason reason) =>
        new(
            new SubtitleProviderOutcome(
                registration.ProviderId,
                SubtitleProviderState.Ok,
                reason,
                quota),
            candidates,
            quota);

    private SearchSubtitlesResult BuildResult(
        MovieId movieId,
        SubtitlePreparationTarget target,
        string languageCode,
        IReadOnlyList<SubtitleProviderRegistration> registrations,
        IReadOnlyList<ProviderSettlement> settlements)
    {
        var ordered = OrderByRegistration(registrations, settlements);
        var candidates = Rank(movieId, ordered, target, languageCode);
        var saveEnabled = subtitlesOptions.Value.SaveEnabled;
        var permitsDownload = registrations.Any(registration => registration.Availability.IsUsable);
        var downloadEnabled = saveEnabled && permitsDownload;
        var quota = ordered
            .Where((_, index) => registrations[index].Availability.IsUsable)
            .Select(settlement => settlement.Quota)
            .FirstOrDefault() ?? SubtitleQuota.Unknown;

        return new SearchSubtitlesResult(
            candidates,
            quota,
            downloadEnabled,
            downloadEnabled ? string.Empty : SubtitleProblemReasons.ReadOnlyLibrary,
            [.. ordered.Select(settlement => settlement.Outcome)]);
    }

    private static IReadOnlyList<ProviderSettlement> OrderByRegistration(
        IReadOnlyList<SubtitleProviderRegistration> registrations,
        IReadOnlyList<ProviderSettlement> settlements)
    {
        var byId = settlements.ToDictionary(settlement => settlement.ProviderId, StringComparer.Ordinal);
        return [.. registrations.Select(registration => byId[registration.ProviderId])];
    }

    private ImmutableArray<SubtitleSearchCandidate> Rank(
        MovieId movieId,
        IReadOnlyList<ProviderSettlement> settlements,
        SubtitlePreparationTarget target,
        string languageCode)
    {
        var orderById = settlements
            .Select((settlement, index) => (settlement.ProviderId, index))
            .ToDictionary(entry => entry.ProviderId, entry => entry.index, StringComparer.Ordinal);
        var videoStem = VideoStem(target.PrimaryFileName);
        var entries = new List<RankedCandidate>();
        foreach (var settlement in settlements)
        {
            foreach (var candidate in settlement.Candidates)
            {
                if (!IsSearchedLanguage(candidate.Language, languageCode))
                {
                    continue;
                }

                var releaseName = candidate.ReleaseName ?? string.Empty;
                entries.Add(new RankedCandidate(
                    candidate,
                    releaseName,
                    SubtitleMatchScorer.Score(videoStem, releaseName, candidate.MatchesMovieHash),
                    orderById[candidate.ProviderId],
                    candidate.ProviderId,
                    settlement.Quota,
                    entries.Count));
            }
        }

        entries.Sort(CompareRanked);
        if (entries.Count == 0)
        {
            return [];
        }

        var issued = binder.IssueRankedBatch(
            movieId,
            languageCode,
            [.. entries.Select(entry => new SubtitleCandidateBindingRequest(
                entry.Candidate,
                entry.ReleaseName,
                entry.Quota))]);
        return [.. entries.Zip(issued, (entry, binding) => new SubtitleSearchCandidate(
            binding.CandidateId,
            languageCode,
            entry.ReleaseName,
            entry.MatchPercent,
            entry.Candidate.DownloadCount,
            entry.ProviderId,
            entry.Candidate.ExplicitHashMatch == true))];
    }

    private static bool IsSearchedLanguage(string? reportedLanguage, string searchedCanonicalLanguage) =>
        SupportedSubtitleLanguages.TryResolve(reportedLanguage, out var resolved)
        && string.Equals(resolved.Code, searchedCanonicalLanguage, StringComparison.Ordinal);

    private static int CompareRanked(RankedCandidate first, RankedCandidate second)
    {
        var explicitResult = CompareExplicit(first, second);
        if (explicitResult != 0)
        {
            return explicitResult;
        }

        var scoreResult = CompareScore(first, second);
        if (scoreResult != 0)
        {
            return scoreResult;
        }

        var orderResult = CompareProviderAndRelease(first, second);
        return orderResult != 0 ? orderResult : first.InputIndex.CompareTo(second.InputIndex);
    }

    private static int CompareExplicit(RankedCandidate first, RankedCandidate second)
    {
        var firstExplicit = first.Candidate.ExplicitHashMatch == true;
        var secondExplicit = second.Candidate.ExplicitHashMatch == true;
        return firstExplicit == secondExplicit ? 0 : firstExplicit ? -1 : 1;
    }

    private static int CompareScore(RankedCandidate first, RankedCandidate second)
    {
        if (first.MatchPercent != second.MatchPercent)
        {
            return second.MatchPercent.CompareTo(first.MatchPercent);
        }

        return first.Candidate.DownloadCount == second.Candidate.DownloadCount
            ? 0
            : second.Candidate.DownloadCount.CompareTo(first.Candidate.DownloadCount);
    }

    private static int CompareProviderAndRelease(RankedCandidate first, RankedCandidate second)
    {
        if (first.ProviderIndex != second.ProviderIndex)
        {
            return first.ProviderIndex.CompareTo(second.ProviderIndex);
        }

        return string.CompareOrdinal(first.ReleaseName, second.ReleaseName);
    }

    private readonly record struct SearchInput(
        string? MovieHash,
        long FileSize,
        string? Title,
        string? ImdbId,
        int? TmdbId,
        int? Year);

    private readonly record struct SearchStep(
        IReadOnlyList<SubtitleCandidate> Candidates,
        SubtitleQuota Quota,
        SubtitleProviderOutcome? Terminal);

    private readonly record struct SearchStepOutcome(
        IReadOnlyList<SubtitleCandidate> Candidates,
        SubtitleQuota Quota,
        SubtitleProviderOutcome? Terminal,
        ProviderFailure? Failure,
        bool Stop);

    private readonly record struct ProviderFailure(SubtitleProviderOutcome Outcome, Exception Exception);

    private sealed record ProviderSettlement(
        SubtitleProviderOutcome Outcome,
        IReadOnlyList<SubtitleCandidate> Candidates,
        SubtitleQuota Quota,
        Exception? Failure = null)
    {
        public string ProviderId => Outcome.ProviderId;
    }

    private readonly record struct RankedCandidate(
        SubtitleCandidate Candidate,
        string ReleaseName,
        int MatchPercent,
        int ProviderIndex,
        string ProviderId,
        SubtitleQuota Quota,
        int InputIndex);
}
