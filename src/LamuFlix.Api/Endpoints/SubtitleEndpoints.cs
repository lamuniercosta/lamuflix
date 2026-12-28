using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Status;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace LamuFlix.Api.Endpoints;

internal static class SubtitleEndpoints
{
    private const string CacheControlHeader = "Cache-Control";
    private const string NoStoreValue = "private, no-store";
    private const string VaryHeader = "Vary";
    private const string SseContentType = "text/event-stream";
    private const string JsonContentType = "application/json";
    private const string ProblemJsonContentType = "application/problem+json";
    private const string ContentTypeOptionsHeader = "X-Content-Type-Options";
    private const string NoSniffValue = "nosniff";
    private const string ContentDispositionHeader = "Content-Disposition";
    private const string SubtitleContentType = "text/vtt; charset=utf-8";
    private const string SidecarContentType = "application/x-subrip";
    private const string AttachmentPrefix = "attachment; filename=\"";
    private const string ExtendedFileNamePrefix = "\"; filename*=UTF-8''";
    private const char UnsafeAsciiReplacement = '_';

    internal static RouteGroupBuilder MapSubtitleEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/subtitles/languages", GetSubtitleLanguagesAsync)
            .WithName("ListSubtitleLanguages")
            .WithSummary("List the supported subtitle languages with the configured preferences first.")
            .Produces<SubtitleLanguagesResponse>()
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id:int}/subtitles/search", SearchSubtitlesAsync)
            .WithName("SearchMovieSubtitles")
            .WithSummary("Search the subtitle provider for ranked candidates in one supported language.")
            .Produces<SubtitleSearchResponse>(StatusCodes.Status200OK, JsonContentType)
            .Produces<SubtitleProviderSettledEventDto>(StatusCodes.Status200OK, SseContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id:int}/subtitles", ListSubtitleTracksAsync)
            .WithName("ListMovieSubtitleTracks")
            .WithSummary("List the eligible sidecar subtitle tracks of a movie.")
            .Produces<SubtitleTrackDto[]>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id:int}/subtitles/{trackId}/content", GetSubtitleContentAsync)
            .WithName("GetMovieSubtitleContent")
            .WithSummary("Serve one eligible sidecar subtitle track converted to WebVTT.")
            .Produces<string>(contentType: SubtitleContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id:int}/subtitles/{trackId}/timing", GetSubtitleTimingAsync)
            .WithName("GetMovieSubtitleTiming")
            .WithSummary("Report the measured subtitle delay for one eligible sidecar subtitle track.")
            .Produces<SubtitleTimingDto>(StatusCodes.Status200OK, JsonContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapPost("/movies/{id:int}/subtitles/download", DownloadSubtitleAsync)
            .WithName("DownloadMovieSubtitle")
            .WithSummary("Download one selected subtitle candidate into the movie Subs folder.")
            .Produces<SubtitleDownloadResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        api.MapGet("/movies/{id}/subtitles/sidecar", GetSubtitleSidecarAsync)
            .WithName("GetMovieSubtitleSidecar")
            .WithSummary("Serve the existing exact-basename sidecar subtitle of a movie without acquisition.")
            .Produces(StatusCodes.Status200OK, typeof(byte[]), SidecarContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        return api;
    }

    private static async Task<Ok<SubtitleLanguagesResponse>> GetSubtitleLanguagesAsync(
        HttpContext httpContext,
        IQueryHandler<GetSubtitleLanguagesQuery, GetSubtitleLanguagesResult> handler,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);

        var result = await handler.HandleAsync(new GetSubtitleLanguagesQuery(), cancellationToken);
        return TypedResults.Ok(new SubtitleLanguagesResponse(
            result.DefaultLanguage,
            [.. result.Languages.Select(language =>
                new SubtitleLanguageOptionDto(language.Code, language.EnglishName, language.NativeName))],
            [.. result.PreferredLanguageCodes]));
    }

    private static async Task<IResult> SearchSubtitlesAsync(
        int id,
        string language,
        HttpContext httpContext,
        IQueryHandler<SearchSubtitlesQuery, SearchSubtitlesResult> handler,
        ISubtitleStatusRecorder recorder,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            if (AcceptsEventStream(httpContext))
            {
                ForceJsonProblem(httpContext);
            }

            throw new SubtitleRequestRejectedException($"Movie id '{id}' is not a valid movie identifier.");
        }

        var progress = AcceptsEventStream(httpContext) ? new SubtitleSearchProgress() : null;
        var query = new SearchSubtitlesQuery(movieId, language) { Progress = progress };
        var search = RunSearchAsync(handler, query, recorder, cancellationToken);
        if (progress is null)
        {
            ApplyHeader(httpContext, VaryHeader, "Accept");
            return TypedResults.Ok(MapSearchResponse(await search));
        }

        httpContext.Response.ContentType = null;
        ApplyHeader(httpContext, VaryHeader, "Accept");
        SubtitleSearchPrepared prepared;
        try
        {
            prepared = await AwaitPreparationAsync(search, progress.Prepared, cancellationToken);
        }
        catch (Exception)
        {
            ForceJsonProblem(httpContext);
            throw;
        }

        var availability = new SubtitleDownloadAvailabilityDto(
            prepared.Availability.Enabled,
            prepared.Availability.Reason);
        return TypedResults.ServerSentEvents(StreamEvents(
            progress,
            prepared.ProviderCount,
            availability,
            search,
            cancellationToken));
    }

    private static bool AcceptsEventStream(HttpContext httpContext)
    {
        foreach (var value in httpContext.Request.Headers.Accept)
        {
            if (value is null)
            {
                continue;
            }

            foreach (var range in value.Split(','))
            {
                if (IsPositiveSseRange(range))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsPositiveSseRange(string range)
    {
        var parts = range.Split(';');
        if (!parts[0].Trim().Equals(SseContentType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var quality = 1.0;
        for (var index = 1; index < parts.Length; index++)
        {
            var parameter = parts[index].Trim();
            if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                double.TryParse(
                    parameter.Substring(2).Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var parsed))
            {
                quality = parsed;
            }
        }

        return quality > 0;
    }

    private static void ForceJsonProblem(HttpContext httpContext)
    {
        httpContext.Response.ContentType = null;
        httpContext.Request.Headers.Accept = ProblemJsonContentType;
    }

    private static async Task<SearchSubtitlesResult> RunSearchAsync(
        IQueryHandler<SearchSubtitlesQuery, SearchSubtitlesResult> handler,
        SearchSubtitlesQuery query,
        ISubtitleStatusRecorder recorder,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await handler.HandleAsync(query, cancellationToken);
            recorder.RecordSearch(true);
            return result;
        }
        catch (Exception)
        {
            recorder.RecordSearch(false);
            throw;
        }
    }

    private static async Task<SubtitleSearchPrepared> AwaitPreparationAsync(
        Task<SearchSubtitlesResult> search,
        Task<SubtitleSearchPrepared> prepared,
        CancellationToken cancellationToken)
    {
        if (await Task.WhenAny(search, prepared) == search)
        {
            await search;
            if (!prepared.IsCompletedSuccessfully)
            {
                throw new InvalidOperationException("The subtitle search ended before the stream snapshot was taken.");
            }
        }

        return await prepared.WaitAsync(cancellationToken);
    }

    private static SubtitleSearchResponse MapSearchResponse(SearchSubtitlesResult result) =>
        new(
            [.. result.Candidates.Select(MapCandidate)],
            new SubtitleQuotaDto(result.Quota.RemainingDownloads, result.Quota.ResetAtUtc),
            new SubtitleDownloadAvailabilityDto(result.DownloadEnabled, result.DownloadReason),
            SubtitleProviderOutcomeWire.Map(result.ProviderOutcomes));

    private static SubtitleSearchCandidateDto MapCandidate(SubtitleSearchCandidate candidate) =>
        new(
            candidate.CandidateId,
            candidate.Language,
            candidate.ReleaseName,
            candidate.MatchPercent,
            candidate.DownloadCount,
            candidate.ProviderId,
            candidate.HashMatch);

    private static async IAsyncEnumerable<SseItem<object>> StreamEvents(
        SubtitleSearchProgress progress,
        int settledProviderCount,
        SubtitleDownloadAvailabilityDto availability,
        Task<SearchSubtitlesResult> search,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var settlement in progress.Settlements.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return new SseItem<object>(
                new SubtitleProviderSettledEventDto(
                    SubtitleProviderOutcomeWire.Map([settlement.Outcome])[0],
                    [.. settlement.Candidates.Select(MapCandidate)],
                    availability),
                "providerSettled");
        }

        await search.WaitAsync(cancellationToken).ConfigureAwait(false);
        yield return new SseItem<object>(
            new SubtitleSearchStreamCompletedDto(settledProviderCount),
            "searchCompleted");
    }

    private static async Task<Ok<SubtitleTrackDto[]>> ListSubtitleTracksAsync(
        int id,
        HttpContext httpContext,
        IQueryHandler<ListSubtitleTracksQuery, ListSubtitleTracksResult> handler,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{id}' is not a valid movie identifier.");
        }

        var result = await handler.HandleAsync(new ListSubtitleTracksQuery(movieId), cancellationToken);
        return TypedResults.Ok(result.Tracks
            .Select(track => new SubtitleTrackDto(
                track.Id,
                track.Label,
                track.Language,
                track.IsDefault,
                track.Provider,
                track.ReleaseName))
            .ToArray());
    }

    private static async Task<ContentHttpResult> GetSubtitleContentAsync(
        int id,
        string trackId,
        HttpContext httpContext,
        IQueryHandler<GetSubtitleContentQuery, SubtitleContentResult> handler,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);
        EnforceNoSniff(httpContext);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{id}' is not a valid movie identifier.");
        }

        var result = await handler.HandleAsync(new GetSubtitleContentQuery(movieId, trackId), cancellationToken);
        return TypedResults.Text(result.WebVtt, SubtitleContentType);
    }

    private static async Task<Ok<SubtitleTimingDto>> GetSubtitleTimingAsync(
        int id,
        string trackId,
        HttpContext httpContext,
        IQueryHandler<GetSubtitleTimingQuery, SubtitleTimingResult> handler,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{id}' is not a valid movie identifier.");
        }

        var result = await handler.HandleAsync(new GetSubtitleTimingQuery(movieId, trackId), cancellationToken);
        return TypedResults.Ok(new SubtitleTimingDto(TimingStatusWire(result.State.Status), result.State.DelayMs));
    }

    private static string TimingStatusWire(SubtitleTimingStatus status) => status switch
    {
        SubtitleTimingStatus.Measuring => "measuring",
        SubtitleTimingStatus.Measured => "measured",
        _ => "unclear",
    };

    private static async Task<Created<SubtitleDownloadResponse>> DownloadSubtitleAsync(
        int id,
        SubtitleDownloadRequest request,
        HttpContext httpContext,
        ICommandHandler<DownloadSubtitleCommand, DownloadSubtitleResult> handler,
        ISubtitleStatusRecorder recorder,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{id}' is not a valid movie identifier.");
        }

        DownloadSubtitleResult result;
        try
        {
            result = await handler.HandleAsync(
                new DownloadSubtitleCommand(movieId, request.CandidateId),
                cancellationToken);
        }
        catch (Exception)
        {
            recorder.RecordDownload(false);
            throw;
        }

        recorder.RecordDownload(true);

        var track = result.Track;
        return TypedResults.Created(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{id}/subtitles"),
            new SubtitleDownloadResponse(
                new SubtitleTrackDto(
                    track.Id,
                    track.Label,
                    track.Language,
                    track.IsDefault,
                    track.Provider,
                    track.ReleaseName),
                new SubtitleQuotaDto(result.Quota.RemainingDownloads, result.Quota.ResetAtUtc)));
    }

    private static async Task<IResult> GetSubtitleSidecarAsync(
        string id,
        HttpContext httpContext,
        IQueryHandler<GetSubtitleSidecarQuery, SubtitleSidecarResult> handler,
        CancellationToken cancellationToken)
    {
        EnforceNoStore(httpContext);
        EnforceNoSniff(httpContext);

        var movieId = ParseMovieId(id);
        var result = await handler.HandleAsync(new GetSubtitleSidecarQuery(movieId), cancellationToken);
        ApplyHeader(httpContext, ContentDispositionHeader, Attachment(result.FileName));
        return TypedResults.Bytes(result.Content, SidecarContentType);
    }

    private static MovieId ParseMovieId(string rawId)
    {
        if (!int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            || !MovieId.TryCreate(value, out var movieId))
        {
            throw new BadHttpRequestException($"Movie id '{rawId}' is not a valid movie identifier.");
        }

        return movieId;
    }

    private static string Attachment(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        if (IsSafeAsciiFileName(fileName))
        {
            return string.Concat(AttachmentPrefix, fileName, "\"");
        }

        var fallback = new StringBuilder(fileName.Length);
        foreach (var character in fileName)
        {
            fallback.Append(IsSafeAscii(character) ? character : UnsafeAsciiReplacement);
        }

        return string.Concat(
            AttachmentPrefix,
            fallback,
            ExtendedFileNamePrefix,
            Uri.EscapeDataString(fileName));
    }

    private static bool IsSafeAsciiFileName(string fileName)
    {
        foreach (var character in fileName)
        {
            if (!IsSafeAscii(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSafeAscii(char character) =>
        character is >= (char)0x20 and <= (char)0x7E && character is not ('"' or '\\');

    private static void EnforceNoSniff(HttpContext httpContext) =>
        ApplyHeader(httpContext, ContentTypeOptionsHeader, NoSniffValue);

    private static void EnforceNoStore(HttpContext httpContext) =>
        ApplyHeader(httpContext, CacheControlHeader, NoStoreValue);

    private static void ApplyHeader(HttpContext httpContext, string name, string value)
    {
        httpContext.Response.Headers[name] = value;
        httpContext.Response.OnStarting(
            static state =>
            {
                var (response, header, headerValue) = ((HttpResponse, string, string))state;
                response.Headers[header] = headerValue;
                return Task.CompletedTask;
            },
            (httpContext.Response, name, value));
    }
}
