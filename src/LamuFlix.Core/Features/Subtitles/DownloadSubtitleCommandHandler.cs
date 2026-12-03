using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Features.Subtitles;

public sealed class DownloadSubtitleCommandHandler(
    IMovieCatalog catalog,
    IMediaLibraryScanner scanner,
    ILibraryFileReader reader,
    ISubtitleSidecarStore store,
    ISubtitleProvider provider,
    SubtitleCandidateBinder binder,
    IOptions<SubtitlesOptions> subtitlesOptions,
    IOptions<SubtitleProviderOptions> providerOptions,
    IOptions<LibraryOptions> libraryOptions,
    ILogger<DownloadSubtitleCommandHandler> logger,
    SubtitleLinkHostRefusals refusals,
    ISubtitleDownloadRecordStore downloadRecords,
    TimeProvider timeProvider,
    SubtitleProviderLookup? lookup = null)
    : ICommandHandler<DownloadSubtitleCommand, DownloadSubtitleResult>
{
    private const string SubsFilePrefix = "Subs/";

    public async Task<DownloadSubtitleResult> HandleAsync(
        DownloadSubtitleCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        SubtitleDiagnostics.TagMovie(command.Id);
        using var activity = SubtitleTelemetry.StartDownload();
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await DownloadAsync(command, cancellationToken);
            SubtitleTelemetry.Complete(
                activity,
                command.Id,
                TelemetryConstants.SucceededOutcome,
                Stopwatch.GetElapsedTime(started));
            logger.LogInformation(
                "Subtitle download for {MovieId} published a {Language} track.",
                command.Id.Value,
                result.Track.Language);
            return result;
        }
        catch (Exception exception)
        {
            SubtitleDiagnostics.TagFailure(exception);
            SubtitleTelemetry.Fail(activity, command.Id, exception);
            throw;
        }
    }

    private async Task<DownloadSubtitleResult> DownloadAsync(
        DownloadSubtitleCommand command,
        CancellationToken cancellationToken)
    {
        var details = await catalog.GetDetailsAsync(command.Id, cancellationToken)
            ?? throw new SubtitleMovieNotFoundException("The movie is not present in the library.");

        var binding = ResolveBinding(command);
        var settings = subtitlesOptions.Value;
        EnsureWritable(settings);
        var boundProvider = await ResolveBoundProviderAsync(binding, cancellationToken);

        reader.AuthorizeFolder(details.Path);
        var target = ResolveTarget(details);
        await store.EnsurePublishableAsync(target.Folder, target.PrimaryFileName, cancellationToken);

        if (binding.LastKnownQuota.IsExhausted)
        {
            throw new SubtitleDownloadQuotaExhaustedException(binding.LastKnownQuota);
        }

        var download = await boundProvider.DownloadAsync(binding.Candidate, cancellationToken);
        EnsureDownloadWithinBound(download.Content, settings);

        EnsureValidSrt(download.Content, libraryOptions.Value);

        var published = await PublishAsync(target, binding, download.Content, settings, cancellationToken);

        var relativePath = SubtitleDownloadPath.Canonicalize(
            string.Concat(SubsFilePrefix, published.FileName));
        var track = BuildTrack(
            command.Id,
            target,
            binding.Language,
            relativePath);
        var providerId = ResolveProviderId(binding);
        var releaseName = string.IsNullOrWhiteSpace(binding.ReleaseName) ? null : binding.ReleaseName;

        return await RecordOrFallbackAsync(
            command,
            target,
            binding,
            track,
            download,
            providerId,
            releaseName,
            relativePath,
            cancellationToken);
    }

    private static void EnsureDownloadWithinBound(byte[] content, SubtitlesOptions settings)
    {
        if (content.Length == 0 || content.Length > settings.MaxSubtitleDownloadBytes)
        {
            throw new SubtitleProviderFailureException(
                "The downloaded subtitle exceeds the configured size bound.");
        }
    }

    private async Task<SubtitlePublishResult> PublishAsync(
        SubtitlePreparationTarget target,
        SubtitleCandidateBinding binding,
        byte[] content,
        SubtitlesOptions settings,
        CancellationToken cancellationToken)
    {
        var published = await store.PublishToSubsAsync(
            target.Folder,
            target.PrimaryFileName,
            binding.Language,
            content,
            settings.MaxSubtitlePublicationAttempts,
            cancellationToken);

        if (published.Outcome is not SubtitlePublishOutcome.Published)
        {
            throw new SubtitleReadOnlyLibraryException(
                "The subtitle could not be published to the Subs folder within the configured attempt ceiling.");
        }

        return published;
    }

    private async Task<DownloadSubtitleResult> RecordOrFallbackAsync(
        DownloadSubtitleCommand command,
        SubtitlePreparationTarget target,
        SubtitleCandidateBinding binding,
        SubtitleTrack track,
        SubtitleDownload download,
        string providerId,
        string? releaseName,
        string relativePath,
        CancellationToken cancellationToken)
    {
        try
        {
            await downloadRecords.UpsertAsync(
                new SubtitleDownloadProvenance(
                    command.Id,
                    relativePath,
                    providerId,
                    releaseName,
                    binding.Language,
                    binding.Candidate.MatchesMovieHash,
                    MatchPercent(target.PrimaryFileName, binding),
                    timeProvider.GetUtcNow()),
                cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to record subtitle download provenance for movie {MovieId} at {RelativePath}.",
                command.Id.Value,
                relativePath);
            return new DownloadSubtitleResult(track, download.Quota);
        }

        return new DownloadSubtitleResult(
            track with
            {
                Provider = string.IsNullOrWhiteSpace(providerId) ? null : providerId,
                ReleaseName = releaseName,
            },
            download.Quota);
    }

    private string ResolveProviderId(SubtitleCandidateBinding binding) =>
        string.IsNullOrWhiteSpace(binding.ProviderId) ? provider.ProviderId : binding.ProviderId;

    private static int? MatchPercent(string primaryFileName, SubtitleCandidateBinding binding)
    {
        if (!binding.Candidate.MatchesMovieHash && string.IsNullOrWhiteSpace(binding.ReleaseName))
        {
            return null;
        }

        return SubtitleMatchScorer.Score(
            Path.GetFileNameWithoutExtension(primaryFileName),
            binding.ReleaseName,
            binding.Candidate.MatchesMovieHash);
    }

    private SubtitlePreparationTarget ResolveTarget(MovieDetails details)
    {
        PrimaryVideo primary;
        try
        {
            primary = scanner.ResolvePrimaryVideo(details.Path);
        }
        catch (InvalidTransitionException exception)
        {
            throw new SubtitleMovieNotFoundException("The movie has no primary video file.", exception);
        }

        return new SubtitlePreparationTarget(
            details.Path,
            primary.Path,
            Path.GetFileName(primary.Path.Value),
            details.Title);
    }

    private SubtitleCandidateBinding ResolveBinding(DownloadSubtitleCommand command) =>
        binder.TryResolve(command.CandidateId, command.Id, out var binding)
            ? binding
            : throw new SubtitleStaleCandidateException(
                "The selected subtitle candidate expired or does not belong to this movie.");

    private static void EnsureWritable(SubtitlesOptions settings)
    {
        if (!settings.SaveEnabled)
        {
            throw new SubtitleReadOnlyLibraryException(
                "Subtitle downloads are disabled for this library.");
        }
    }

    private async Task<ISubtitleProvider> ResolveBoundProviderAsync(
        SubtitleCandidateBinding binding,
        CancellationToken cancellationToken)
    {
        if (lookup is null)
        {
            EnsureLegacyProviderConfigured();
            EnsureNoRefusedHost();
            return provider;
        }

        var providerId = string.IsNullOrWhiteSpace(binding.ProviderId)
            ? provider.ProviderId
            : binding.ProviderId;
        if (!lookup.TryGet(providerId, out var registration) || !registration.Availability.IsUsable)
        {
            throw new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.");
        }

        if (!string.Equals(registration.Provider.ProviderId, providerId, StringComparison.Ordinal))
        {
            throw new SubtitleStaleCandidateException(
                "The selected subtitle candidate expired or does not belong to this movie.");
        }

        EnsureNoRefusedHost();
        await registration.ReserveAsync(cancellationToken);
        return registration.Provider;
    }

    private void EnsureLegacyProviderConfigured()
    {
        try
        {
            _ = providerOptions.Value;
        }
        catch (OptionsValidationException exception)
        {
            throw new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.",
                exception);
        }
    }

    private void EnsureNoRefusedHost()
    {
        if (refusals.TryGetRefused(out var host))
        {
            throw new SubtitleProviderNotConfiguredException(
                $"The subtitle provider served a download link from host '{host}', which {SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)} does not allow. Fix the setting and restart the API.");
        }
    }

    private static void EnsureValidSrt(byte[] payload, LibraryOptions libraryOptions)
    {
        try
        {
            _ = SubtitleWebVttConverter.Convert(
                SubtitleTextDecoder.Decode(payload),
                new SubtitleConversionLimits(
                    libraryOptions.MaxSubtitleCues,
                    libraryOptions.MaxSubtitleLineCharacters,
                    libraryOptions.MaxSubtitleOutputBytes));
        }
        catch (ValidationException exception)
        {
            throw new SubtitleProviderFailureException(
                "The downloaded subtitle is not a valid SRT document.",
                exception);
        }
    }

    private SubtitleTrack BuildTrack(
        MovieId movieId,
        SubtitlePreparationTarget target,
        string languageCode,
        string relativePath)
    {
        var token = SubtitleTrackToken.For(movieId, relativePath);

        foreach (var candidate in SubtitleSidecarDiscovery.Discover(
                     target.PrimaryFileName,
                     reader.EnumerateFiles(target.Folder)))
        {
            if (string.Equals(candidate.FileName, relativePath, StringComparison.Ordinal))
            {
                return new SubtitleTrack(token, candidate.Label, candidate.Language, candidate.IsDefault);
            }
        }

        var label = SupportedSubtitleLanguages.TryResolve(languageCode, out var language)
            ? language.EnglishName
            : languageCode;
        return new SubtitleTrack(token, label, languageCode, IsDefault: false);
    }
}
