using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.IntegrationTests;

internal sealed class TestEgressGuardHandler : DelegatingHandler
{
    public const int MaxRedirectHops = 5;
    public const string BlockedRequestMessagePrefix = "Test host blocked a request to a non-loopback host: ";

    private const string DowngradeMessagePrefix = "Test host refused an HTTPS downgrade to: ";

    private readonly IReadOnlySet<string> allowedHosts;
    private readonly bool followRedirects;

    public TestEgressGuardHandler(IEnumerable<string>? allowedHosts = null, bool followRedirects = true)
    {
        this.allowedHosts = new HashSet<string>(allowedHosts ?? [], StringComparer.OrdinalIgnoreCase);
        this.followRedirects = followRedirects;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendGuardedAsync(request, cancellationToken);
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendGuardedAsync(request, cancellationToken).GetAwaiter().GetResult();
    }

    private static string NormalizeHost(Uri uri) => uri.IdnHost.Trim('[', ']').ToLowerInvariant();

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.Moved
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static HttpMethod NextMethod(HttpMethod method, HttpStatusCode status) =>
        method == HttpMethod.Post
        && status is HttpStatusCode.Moved or HttpStatusCode.Found or HttpStatusCode.SeeOther
            ? HttpMethod.Get
            : method;

    private static Uri Resolve(Uri current, Uri location) =>
        location.IsAbsoluteUri ? location : new Uri(current, location);

    private async Task<HttpResponseMessage> SendGuardedAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        EnsureAllowed(request.RequestUri);
        if (!followRedirects)
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var snapshot = await RequestSnapshot.CaptureAsync(request, cancellationToken).ConfigureAwait(false);
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!IsRedirect(response.StatusCode)
            || response.Headers.Location is not { } location
            || request.RequestUri is not { } origin)
        {
            return response;
        }

        return await FollowAsync(
                GuardOrigin.Of(origin),
                snapshot,
                response,
                location,
                1,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> FollowAsync(
        GuardOrigin origin,
        RequestSnapshot snapshot,
        HttpResponseMessage response,
        Uri location,
        int hops,
        CancellationToken cancellationToken)
    {
        var target = Resolve(origin.Uri, location);
        EnsureAllowed(target);
        EnsureNoDowngrade(origin, target);
        if (hops > MaxRedirectHops)
        {
            throw new HttpRequestException(string.Concat(
                "Test host blocked a redirect exceeding ",
                nameof(MaxRedirectHops),
                " (",
                MaxRedirectHops.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ") at ",
                target.ToString()));
        }

        var status = response.StatusCode;
        response.Dispose();
        var method = NextMethod(snapshot.Method, status);
        var redirect = snapshot.CreateRedirect(target, method, keepAuthorization: origin.Matches(target));
        using var next = redirect.Request;
        var nextResponse = await base.SendAsync(next, cancellationToken).ConfigureAwait(false);
        if (!IsRedirect(nextResponse.StatusCode) || nextResponse.Headers.Location is not { } nextLocation)
        {
            return nextResponse;
        }

        return await FollowAsync(
                GuardOrigin.Of(target),
                redirect.Snapshot,
                nextResponse,
                nextLocation,
                hops + 1,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private void EnsureAllowed(Uri? uri)
    {
        if (uri is not { IsAbsoluteUri: true })
        {
            throw new HttpRequestException(BlockedRequestMessagePrefix + "(relative uri)");
        }

        var host = NormalizeHost(uri);
        if (allowedHosts.Contains(host)
            || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)))
        {
            return;
        }

        throw new HttpRequestException(BlockedRequestMessagePrefix + host);
    }

    private static void EnsureNoDowngrade(GuardOrigin origin, Uri target)
    {
        if (origin.Scheme == Uri.UriSchemeHttps && target.Scheme == Uri.UriSchemeHttp)
        {
            throw new HttpRequestException(DowngradeMessagePrefix + NormalizeHost(target));
        }
    }

    private readonly record struct GuardOrigin(Uri Uri, string Scheme, string Host, int Port)
    {
        public static GuardOrigin Of(Uri uri) =>
            new(uri, uri.Scheme.ToLowerInvariant(), NormalizeHost(uri), uri.Port);

        public bool Matches(Uri target) =>
            Scheme == target.Scheme.ToLowerInvariant()
            && Host == NormalizeHost(target)
            && Port == target.Port;
    }

    private sealed class RequestSnapshot
    {
        private readonly List<KeyValuePair<string, string>> headers;
        private readonly byte[]? content;
        private readonly string? contentType;

        private RequestSnapshot(
            HttpMethod method,
            List<KeyValuePair<string, string>> headers,
            byte[]? content,
            string? contentType)
        {
            Method = method;
            this.headers = headers;
            this.content = content;
            this.contentType = contentType;
        }

        public HttpMethod Method { get; }

        private static List<KeyValuePair<string, string>> ReadHeaders(HttpRequestMessage request) =>
            [.. request.Headers
                .SelectMany(header => header.Value.Select(value =>
                    new KeyValuePair<string, string>(header.Key, value)))];

        public static async Task<RequestSnapshot> CaptureAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = ReadHeaders(request);
            var content = request.Content is null
                ? null
                : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var contentType = request.Content?.Headers.ContentType?.ToString();
            return new RequestSnapshot(request.Method, headers, content, contentType);
        }

        public (HttpRequestMessage Request, RequestSnapshot Snapshot) CreateRedirect(Uri target, HttpMethod method, bool keepAuthorization)
        {
            var next = new HttpRequestMessage(method, target);
            var nextHeaders = new List<KeyValuePair<string, string>>(headers.Count);
            foreach (var header in headers)
            {
                if (!keepAuthorization
                    && header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
                nextHeaders.Add(header);
            }

            byte[]? nextContent = null;
            string? nextContentType = null;
            if (content is not null && method == Method)
            {
                nextContent = content;
                nextContentType = contentType;
                next.Content = new ByteArrayContent(nextContent);
                if (nextContentType is not null)
                {
                    next.Content.Headers.TryAddWithoutValidation("Content-Type", nextContentType);
                }
            }

            return (next, new RequestSnapshot(method, nextHeaders, nextContent, nextContentType));
        }
    }
}
