using System;
using System.Globalization;
using System.Net;

namespace LamuFlix.Infrastructure.Adapters;

internal static class OutboundConnectAddressPolicy
{
    private const string LinkLocalIpv4 = "169.254.0.0/16";
    private const string LinkLocalIpv6 = "fe80::/10";
    private const string AlibabaMetadataIpv4 = "100.100.100.200/32";
    private const string AwsMetadataIpv6 = "fd00:ec2::254/128";
    private const string UnspecifiedIpv4 = "0.0.0.0/8";
    private const string UnspecifiedIpv6 = "::/128";
    private const string MulticastIpv4 = "224.0.0.0/4";
    private const string MulticastIpv6 = "ff00::/8";
    private const string BroadcastIpv4 = "255.255.255.255/32";

    private const string LoopbackIpv4 = "127.0.0.0/8";
    private const string LoopbackIpv6 = "::1/128";
    private const string PrivateIpv4_10 = "10.0.0.0/8";
    private const string PrivateIpv4_172 = "172.16.0.0/12";
    private const string PrivateIpv4_192 = "192.168.0.0/16";
    private const string CarrierGradeNatIpv4 = "100.64.0.0/10";
    private const string UniqueLocalIpv6 = "fc00::/7";
    private const string BenchmarkIpv4 = "198.18.0.0/15";

    internal static bool IsAllowed(IPAddress address, bool applyStricterSet, bool relaxStricterSet)
    {
        var normalized = Normalize(address);
        if (MatchesAny(normalized, MandatoryEntries))
        {
            return false;
        }

        return !applyStricterSet || relaxStricterSet || !MatchesAny(normalized, SubtitleEntries);
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static string[] MandatoryEntries =>
    [
        LinkLocalIpv4,
        LinkLocalIpv6,
        AlibabaMetadataIpv4,
        AwsMetadataIpv6,
        UnspecifiedIpv4,
        UnspecifiedIpv6,
        MulticastIpv4,
        MulticastIpv6,
        BroadcastIpv4
    ];

    private static string[] SubtitleEntries =>
    [
        LoopbackIpv4,
        LoopbackIpv6,
        PrivateIpv4_10,
        PrivateIpv4_172,
        PrivateIpv4_192,
        CarrierGradeNatIpv4,
        UniqueLocalIpv6,
        BenchmarkIpv4
    ];

    private static bool MatchesAny(IPAddress address, string[] entries)
    {
        var bytes = address.GetAddressBytes();
        foreach (var entry in entries)
        {
            if (Matches(bytes, entry))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches(byte[] address, string entry)
    {
        var separator = entry.IndexOf('/');
        var network = IPAddress.Parse(entry.AsSpan(0, separator));
        var prefixLength = int.Parse(entry.AsSpan(separator + 1), CultureInfo.InvariantCulture);
        var networkBytes = network.GetAddressBytes();
        if (networkBytes.Length != address.Length)
        {
            return false;
        }

        var wholeBytes = prefixLength / 8;
        for (var index = 0; index < wholeBytes; index++)
        {
            if (address[index] != networkBytes[index])
            {
                return false;
            }
        }

        var remainingBits = prefixLength % 8;
        if (remainingBits == 0)
        {
            return true;
        }

        var mask = (byte)(byte.MaxValue << (8 - remainingBits));
        return (address[wholeBytes] & mask) == (networkBytes[wholeBytes] & mask);
    }
}
