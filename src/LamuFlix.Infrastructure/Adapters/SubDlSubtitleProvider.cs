using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Infrastructure.Adapters;

public sealed partial class SubDlSubtitleProvider(
    HttpClient httpClient,
    IOptions<ArchiveSubtitleProviderOptions> optionsProvider,
    TimeProvider timeProvider,
    ILogger<SubDlSubtitleProvider> logger) : ISubtitleProvider
{
    public const string ProviderName = "SubDL";
    public const string HttpClientName = "subdl";

    private const string SearchPath = "api/v2/subtitles/search";
    private const string MovieSearchPath = "api/v2/movies/search";
    private const string DownloadPath = "api/v2/subtitles/{0}/download";
    private const string ApiKeyHeader = "X-API-Key";
    private const string MovieType = "movie";
    private const int MaxRedirects = 3;
    private const string FileReferencePrefix = ProviderName + ":nid:";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ProviderId => ProviderName;

    public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities =>
        [SubtitleSearchInputKind.ImdbId, SubtitleSearchInputKind.TmdbId, SubtitleSearchInputKind.TitleAndYear];

    private static ZipSubtitleArchiveLimits Limits(ArchiveSubtitleProviderOptions options) => new(
        options.MaxCompressedArchiveBytes,
        options.MaxExpandedArchiveBytes,
        options.MaxArchiveEntries);

    public async Task<SubtitleSearchResult> SearchAsync(
        SubtitleSearch search,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var options = RequireUsableOptions();
        if (ResolveSearchLanguage(search.PreferredLanguages) is not { } language)
        {
            return NotOffered();
        }

        var candidates = await SearchCandidatesAsync(
            search, language.Canonical, language.ProviderCode, options, cancellationToken);
        return Succeeded(candidates);
    }

    // One two-way mapping anchored to the app catalog as the canonical authority (FR-001). Read in both
    // directions from this single table so no second independent table can drift (FR-021).
    private static (string Canonical, string Provider)[] LanguageMappings() =>
    [
        ("pt-BR", "BR_PT"),
        ("pt", "PT"),
        ("en", "EN"),
        ("es", "ES"),
        ("ko", "KO"),
    ];

    private static string? ToProviderCode(string canonical)
    {
        foreach (var (appCode, providerCode) in LanguageMappings())
        {
            if (string.Equals(appCode, canonical, StringComparison.OrdinalIgnoreCase))
            {
                return providerCode;
            }
        }

        return null;
    }

    private static string? ToCanonicalCode(string? providerCode)
    {
        if (string.IsNullOrWhiteSpace(providerCode))
        {
            return null;
        }

        var trimmed = providerCode.Trim();
        foreach (var (appCode, wireCode) in LanguageMappings())
        {
            if (string.Equals(wireCode, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return appCode;
            }
        }

        return null;
    }

    private static (string Canonical, string ProviderCode)? ResolveSearchLanguage(
        IReadOnlyList<string> preferredLanguages)
    {
        if (preferredLanguages is not { Count: 1 }
            || !SupportedSubtitleLanguages.TryResolve(preferredLanguages[0], out var language))
        {
            return null;
        }

        return ToProviderCode(language.Code) is { } providerCode ? (language.Code, providerCode) : null;
    }

    private SubtitleSearchResult Succeeded(IReadOnlyList<SubtitleCandidate> candidates) =>
        new(candidates, SubtitleQuota.Unknown)
        {
            ProviderId = ProviderId,
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome(
                    ProviderName, SubtitleProviderState.Ok, SubtitleProviderReason.Ok, SubtitleQuota.Unknown),
            ],
        };

    private SubtitleSearchResult NotOffered() =>
        new([], SubtitleQuota.Unknown)
        {
            ProviderId = ProviderId,
            ProviderOutcomes =
            [
                new SubtitleProviderOutcome(
                    ProviderName,
                    SubtitleProviderState.Ok,
                    SubtitleProviderReason.LanguageNotOffered,
                    SubtitleQuota.Unknown),
            ],
        };

    public async Task<SubtitleDownload> DownloadAsync(
        SubtitleCandidate candidate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var options = RequireUsableOptions();
        var nId = ReadNId(candidate);
        ValidateNId(nId);
        var endpoint = ResolveEndpoint(options.BaseUrl, FormatDownloadPath(nId));
        if (endpoint is null || !SubtitleHostMatcher.IsListed(endpoint.IdnHost, options.DownloadAllowedHosts))
        {
            throw new SubtitleProviderFailureException("The subtitle archive endpoint is not allowed.");
        }

        using var timeout = new CancellationTokenSource(options.RequestTimeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var response = await SendDownloadAsync(endpoint, options, linked, cancellationToken);
        EnsureAccepted(response);
        if (response.Content.Headers.ContentLength > options.MaxCompressedArchiveBytes)
        {
            await linked.CancelAsync();
            throw new SubtitleProviderFailureException("The subtitle archive exceeded the configured size bound.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
        var selection = await ZipSubtitleArchiveReader.ReadAsync(
            stream,
            Limits(options),
            string.IsNullOrWhiteSpace(candidate.ReleaseName) ? ProviderName : candidate.ReleaseName,
            linked.Token,
            leaveStreamOpen: false);
        if (!selection.IsSuccess || selection.Content is null)
        {
            if (selection.FailureReason == ZipSubtitleArchiveFailureReason.CompressedLimitExceeded)
            {
                await linked.CancelAsync();
            }

            throw new SubtitleProviderFailureException(SelectionMessage(selection.FailureReason));
        }

        return new SubtitleDownload(selection.Content, SubtitleQuota.Unknown) { ProviderId = ProviderId };
    }

    private ArchiveSubtitleProviderOptions RequireUsableOptions()
    {
        ArchiveSubtitleProviderOptions options;
        try
        {
            options = optionsProvider.Value;
        }
        catch (OptionsValidationException exception)
        {
            throw new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.",
                exception);
        }

        if (!options.Enabled || string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.");
        }

        var validation = new ArchiveSubtitleProviderOptionsValidator().Validate(null, options);
        if (!validation.Succeeded)
        {
            throw new SubtitleProviderNotConfiguredException(
                "The subtitle provider acquisition settings are missing or invalid.");
        }

        return options;
    }

    private async Task<IReadOnlyList<SubtitleCandidate>> SearchCandidatesAsync(
        SubtitleSearch search,
        string searchLanguage,
        string providerCode,
        ArchiveSubtitleProviderOptions options,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(search.ImdbId))
        {
            return await SearchSubtitlesAsync(
                Query(("imdb_id", search.ImdbId.Trim()), ("languages", providerCode), ("type", MovieType)),
                searchLanguage,
                options,
                cancellationToken);
        }

        if (search.TmdbId is > 0)
        {
            return await SearchSubtitlesAsync(
                Query(
                    ("languages", providerCode),
                    ("tmdb_id", search.TmdbId.Value.ToString(CultureInfo.InvariantCulture)),
                    ("type", MovieType)),
                searchLanguage,
                options,
                cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(search.Title) || search.Year is null)
        {
            return [];
        }

        var movieEndpoint = RequireEndpoint(options.BaseUrl, MovieSearchPath, options.SearchAllowedHosts);
        var movieQuery = Query(("q", search.Title.Trim()), ("type", MovieType));
        using var movieResponse = await SendAsync(movieEndpoint, movieQuery, options, cancellationToken);
        EnsureAccepted(movieResponse);
        var movies = await ReadJsonAsync<MovieSearchResponse>(movieResponse, cancellationToken);
        if (movies.Matches(search.Year.Value) is not { } sdId)
        {
            return [];
        }

        return await SearchSubtitlesAsync(
            Query(("languages", providerCode), ("sd_id", sdId)),
            searchLanguage,
            options,
            cancellationToken);
    }

    private async Task<IReadOnlyList<SubtitleCandidate>> SearchSubtitlesAsync(
        string query,
        string searchLanguage,
        ArchiveSubtitleProviderOptions options,
        CancellationToken cancellationToken)
    {
        var endpoint = RequireSearchEndpoint(options);
        using var response = await SendAsync(endpoint, query, options, cancellationToken);
        EnsureAccepted(response);
        var body = await ReadJsonAsync<SubtitleSearchResponse>(response, cancellationToken);
        return body.Candidates(searchLanguage);
    }

    private static Uri RequireSearchEndpoint(ArchiveSubtitleProviderOptions options) =>
        RequireEndpoint(options.BaseUrl, SearchPath, options.SearchAllowedHosts);

    private static Uri RequireEndpoint(string baseUrl, string path, IReadOnlyList<string> allowedHosts) =>
        SubtitleRequestUriPolicy.TryBuildEndpoint(baseUrl, path) is { } endpoint
        && string.Equals(endpoint.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
        && SubtitleHostMatcher.IsListed(endpoint.IdnHost, allowedHosts)
            ? endpoint
            : throw new SubtitleProviderFailureException("The subtitle provider endpoint is not allowed.");

    private static Uri? ResolveEndpoint(string baseUrl, string relativePath) =>
        SubtitleRequestUriPolicy.TryBuildEndpoint(baseUrl, relativePath);

    private static string FormatDownloadPath(string nId) =>
        string.Format(CultureInfo.InvariantCulture, DownloadPath, Uri.EscapeDataString(nId));

    private static string Query(params (string Name, string Value)[] parameters) => string.Join(
        '&',
        parameters
            .OrderBy(parameter => parameter.Name, StringComparer.Ordinal)
            .Select(parameter => string.Concat(
                parameter.Name,
                "=",
                Uri.EscapeDataString(parameter.Value))));

    private async Task<HttpResponseMessage> SendAsync(
        Uri endpoint,
        string query,
        ArchiveSubtitleProviderOptions options,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(options.RequestTimeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var uri = new UriBuilder(endpoint) { Query = query }.Uri;
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation(ApiKeyHeader, options.ApiKey);
        try
        {
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SubtitleProviderTimeoutException();
        }
        catch (HttpRequestException exception)
        {
            throw new SubtitleProviderFailureException("The subtitle provider could not be reached.", exception);
        }
    }

    private async Task<HttpResponseMessage> SendDownloadAsync(
        Uri endpoint,
        ArchiveSubtitleProviderOptions options,
        CancellationTokenSource linked,
        CancellationToken callerToken)
    {
        var current = endpoint;
        var withCredential = true;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            if (withCredential)
            {
                request.Headers.TryAddWithoutValidation(ApiKeyHeader, options.ApiKey);
            }

            HttpResponseMessage response;
            try
            {
                response = await httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    linked.Token);
            }
            catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
            {
                throw new SubtitleProviderTimeoutException();
            }
            catch (HttpRequestException exception)
            {
                throw new SubtitleProviderFailureException("The subtitle provider could not be reached.", exception);
            }

            if (!IsRedirect(response) || response.Headers.Location is null)
            {
                return response;
            }

            var next = ResolveRedirect(current, response.Headers.Location, options);
            response.Dispose();
            if (next is null || hop == MaxRedirects)
            {
                Log.RefusedRedirect(logger, "unsafe_download_redirect");
                throw new SubtitleProviderFailureException("The subtitle archive redirect is not allowed.");
            }

            current = next;
            withCredential = false;
        }

        Log.RefusedRedirect(logger, "download_redirect_limit");
        throw new SubtitleProviderFailureException("The subtitle archive redirect is not allowed.");
    }

    private static Uri? ResolveRedirect(Uri current, Uri location, ArchiveSubtitleProviderOptions options)
    {
        var next = location.IsAbsoluteUri ? location : new Uri(current, location);
        return string.Equals(next.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && next.UserInfo.Length == 0
            && SubtitleHostMatcher.IsListed(next.IdnHost, options.DownloadAllowedHosts)
                ? next
                : null;
    }

    private static bool IsRedirect(HttpResponseMessage response) =>
        (int)response.StatusCode is >= 300 and < 400;

    private static void EnsureAccepted(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new SubtitleQuotaExceededException(TimeSpan.Zero);
        }

        if (IsRedirect(response))
        {
            throw new SubtitleProviderFailureException("The subtitle provider attempted to redirect the request.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new SubtitleProviderFailureException("The subtitle provider rejected the request.");
        }
    }

    private static async Task<T> ReadJsonAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
        where T : class, new()
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(SerializerOptions, cancellationToken) ?? new T();
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new SubtitleProviderFailureException("The subtitle provider returned an unusable response.", exception);
        }
    }

    private static string ReadNId(SubtitleCandidate candidate)
    {
        var prefix = FileReferencePrefix;
        if (candidate.FileReference.StartsWith(prefix, StringComparison.Ordinal)
            && candidate.FileReference.Length > prefix.Length)
        {
            return candidate.FileReference[prefix.Length..];
        }

        throw new SubtitleProviderFailureException("The selected subtitle candidate has no provider file reference.");
    }

    private static void ValidateNId(string nId)
    {
        if (nId.Contains('/') || nId.Contains('\\') || nId.Contains('%')
            || nId.Contains('?') || nId.Contains('#') || nId.Any(char.IsWhiteSpace)
            || nId is "." or "..")
        {
            throw new SubtitleProviderFailureException("The selected subtitle candidate has an invalid identifier.");
        }
    }

    private static string SelectionMessage(ZipSubtitleArchiveFailureReason? reason) => reason switch
    {
        ZipSubtitleArchiveFailureReason.CompressedLimitExceeded or
        ZipSubtitleArchiveFailureReason.ExpandedLimitExceeded or
        ZipSubtitleArchiveFailureReason.EntryLimitExceeded =>
            "The subtitle archive exceeded the configured size bound.",
        ZipSubtitleArchiveFailureReason.UnsafeEntryName =>
            "The subtitle archive contains an unsafe entry name.",
        ZipSubtitleArchiveFailureReason.NoSubtitleEntry =>
            "The subtitle archive contains no subtitle entry.",
        ZipSubtitleArchiveFailureReason.InvalidSubtitlePayload =>
            "The selected subtitle is not a valid SRT document.",
        _ => "The subtitle archive could not be read.",
    };

    private sealed class MovieSearchResponse
    {
        [JsonPropertyName("results")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public MovieEntry[]? Results { get; init; }

        public string? Matches(int year) => Entries()
            .FirstOrDefault(entry => entry.Year == year && !string.IsNullOrWhiteSpace(entry.SdId))
            ?.SdId;

        private IEnumerable<MovieEntry> Entries() => Results ?? [];
    }

    private sealed class MovieEntry
    {
        [JsonPropertyName("sd_id")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public string? SdId { get; init; }

        [JsonPropertyName("year")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public int? Year { get; init; }
    }

    private sealed class SubtitleSearchResponse
    {
        [JsonPropertyName("subtitles")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public SubtitleEntry[]? Subtitles { get; init; }

        public IReadOnlyList<SubtitleCandidate> Candidates(string searchedCanonicalLanguage)
        {
            var candidates = new List<SubtitleCandidate>();
            foreach (var entry in Subtitles ?? [])
            {
                var nId = entry.NId;
                if (string.IsNullOrWhiteSpace(nId))
                {
                    continue;
                }

                if (ToCanonicalCode(entry.Language) is not { } language
                    || !string.Equals(language, searchedCanonicalLanguage, StringComparison.Ordinal))
                {
                    continue;
                }

                candidates.Add(ToCandidate(entry, nId, language));
            }

            return candidates;
        }

        private static SubtitleCandidate ToCandidate(SubtitleEntry entry, string nId, string language)
        {
            return new SubtitleCandidate(
                StableIdentifier(nId),
                language,
                entry.Downloads > 0 ? entry.Downloads.Value : 0,
                MatchesMovieHash: false,
                entry.ReleaseName)
            {
                ProviderId = ProviderName,
                FileReference = string.Concat(FileReferencePrefix, nId),
            };
        }

        private static long StableIdentifier(string value)
        {
            const ulong offset = 14695981039346656037;
            const ulong prime = 1099511628211;
            var hash = offset;
            foreach (var character in Encoding.UTF8.GetBytes(value))
            {
                hash = (hash ^ character) * prime;
            }

            var identifier = (long)(hash & 0x7FFF_FFFF_FFFF_FFFFUL);
            return identifier > 0 ? identifier : 1;
        }
    }

    private sealed class SubtitleEntry
    {
        [JsonPropertyName("n_id")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public string? NId { get; init; }

        [JsonPropertyName("language")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public string? Language { get; init; }

        [JsonPropertyName("release_name")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public string? ReleaseName { get; init; }

        [JsonPropertyName("downloads")]
        // ReSharper disable once UnusedAutoPropertyAccessor.Local // Assigned by System.Text.Json.
        public int? Downloads { get; init; }
    }
}
