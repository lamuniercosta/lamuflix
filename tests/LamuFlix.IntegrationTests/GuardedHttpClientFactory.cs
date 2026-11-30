using System;
using System.Collections.Generic;
using System.Net.Http;

namespace LamuFlix.IntegrationTests;

internal static class GuardedHttpClientFactory
{
    public static HttpClient Create(
        HttpMessageHandler innerHandler,
        bool followRedirects = true,
        IEnumerable<string>? allowedHosts = null,
        Uri? baseAddress = null,
        TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(innerHandler);
        if (followRedirects)
        {
            DisableAutoRedirect(innerHandler);
        }

        var client = new HttpClient(new TestEgressGuardHandler(allowedHosts, followRedirects)
        {
            InnerHandler = innerHandler,
        });
        if (baseAddress is not null)
        {
            client.BaseAddress = baseAddress;
        }

        if (timeout is not null)
        {
            client.Timeout = timeout.Value;
        }

        return client;
    }

    public static bool DisableAutoRedirect(HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var current = handler;
        while (current is DelegatingHandler delegating)
        {
            if (delegating.InnerHandler is null)
            {
                return false;
            }

            current = delegating.InnerHandler;
        }

        return current switch
        {
            HttpClientHandler client => SetAndReturn(client.AllowAutoRedirect, client),
            SocketsHttpHandler sockets => SetAndReturn(sockets.AllowAutoRedirect, sockets),
            _ => false,
        };
    }

    private static bool SetAndReturn(bool original, HttpClientHandler handler)
    {
        handler.AllowAutoRedirect = false;
        return original;
    }

    private static bool SetAndReturn(bool original, SocketsHttpHandler handler)
    {
        handler.AllowAutoRedirect = false;
        return original;
    }
}
