using System;
using System.Collections.Generic;
using LamuFlix.Core.Options;

namespace LamuFlix.Infrastructure.Adapters;

public sealed record SubtitleRequestPolicy(
    string ProviderId,
    IReadOnlyList<string> AllowedHosts,
    bool AllowsPlainHttp,
    bool PlainHttpOptIn,
    bool UsesCredentials,
    bool HasCredentialConfiguration,
    bool IsHttpsOnly)
{
    public bool IsPermitted(Uri? uri)
    {
        if (uri is null || !uri.IsAbsoluteUri || uri.Host.Length == 0)
        {
            return false;
        }

        if (!SubtitleRequestUriPolicy.IsAllowedHost(uri.IdnHost, AllowedHosts))
        {
            return false;
        }

        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !IsHttpsOnly
            && uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && AllowsPlainHttp
            && PlainHttpOptIn
            && !UsesCredentials
            && !HasCredentialConfiguration;
    }
}

internal static class SubtitleRequestUriPolicy
{
    public static bool IsPermitted(Uri? uri, IReadOnlyList<string> allowedHosts)
    {
        if (uri is null || !uri.IsAbsoluteUri || allowedHosts.Count == 0)
        {
            return false;
        }

        return IsAllowedScheme(uri) && IsAllowedHost(uri.Host, allowedHosts);
    }

    public static bool IsAllowedRedirect(Uri source, Uri destination, SubtitleRequestPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(policy);

        return policy.IsPermitted(destination)
            && string.Equals(source.Authority, destination.Authority, StringComparison.OrdinalIgnoreCase)
            && !(source.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && destination.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsAllowedHost(string host, IReadOnlyList<string> allowedHosts) =>
        SubtitleHostMatcher.IsListed(host, allowedHosts);

    public static Uri? TryBuildEndpoint(string baseUrl, string relativePath)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var root))
        {
            return null;
        }

        var normalized = root.AbsoluteUri.EndsWith('/') ? root.AbsoluteUri : string.Concat(root.AbsoluteUri, "/");
        return Uri.TryCreate(new Uri(normalized, UriKind.Absolute), relativePath, out var endpoint) ? endpoint : null;
    }

    private static bool IsAllowedScheme(Uri uri) =>
        uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
