using System;
using System.Collections.Generic;
using System.Globalization;
using WireMock.Server;

namespace LamuFlix.IntegrationTests;

public abstract class ProviderContractHarness
{
    private readonly WireMockServer server;

    protected ProviderContractHarness(bool useHttps = false) =>
        server = useHttps ? LoopbackWireMock.StartHttps() : LoopbackWireMock.Start();

    protected WireMockServer Server => server;

    protected Uri ServerBaseUrl => new(server.Urls[0]);

    protected static Dictionary<string, string?> CopySettings(IDictionary<string, string?>? overrides) =>
        overrides is null
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : new Dictionary<string, string?>(overrides, StringComparer.Ordinal);

    protected static string RetryAfterSeconds(TimeSpan retryAfter) =>
        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);

    protected void StopServer()
    {
        server.Stop();
        server.Dispose();
    }
}
