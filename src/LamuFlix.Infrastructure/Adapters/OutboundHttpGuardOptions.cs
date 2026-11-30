using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Adapters;

internal sealed class OutboundHttpGuardOptions
{
    internal const string StrictSubtitleRequestKey = "LamuFlix.Infrastructure.Adapters.StrictSubtitleRequest";

    // ReSharper disable once UnusedAutoPropertyAccessor.Global - set only in test composition.
    internal bool RelaxSubtitlePrivateAddressDenials { get; set; }

    internal Func<string, CancellationToken, Task<IPAddress[]?>> ResolveAddresses { get; set; } =
        static async (host, token) =>
            (IPAddress[]?)await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);

    internal Func<IPEndPoint, CancellationToken, ValueTask<Stream>> Connect { get; set; } =
        static (endpoint, token) => ConnectAsync(endpoint, token);

    private static async ValueTask<Stream> ConnectAsync(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        var socket = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
