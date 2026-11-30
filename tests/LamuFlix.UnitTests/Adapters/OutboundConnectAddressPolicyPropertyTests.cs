using System.Net;
using FsCheck.Xunit;
using LamuFlix.Infrastructure.Adapters;

namespace LamuFlix.UnitTests.Adapters;

public sealed class OutboundConnectAddressPolicyPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool IsAllowed_MandatoryDeniedAddresses_StayDeniedWithTheSubtitleOverride(byte octet)
    {
        var addresses = new[]
        {
            $"169.254.{octet}.1",
            $"0.0.{octet}.1",
            $"224.{octet}.0.1",
            "255.255.255.255",
            $"fe80::{octet:x}",
            $"ff00::{octet:x}",
        };

        foreach (var text in addresses)
        {
            var address = IPAddress.Parse(text);
            OutboundConnectAddressPolicy.IsAllowed(address, false, false).ShouldBeFalse();
            OutboundConnectAddressPolicy.IsAllowed(address, true, false).ShouldBeFalse();
            OutboundConnectAddressPolicy.IsAllowed(address, true, true).ShouldBeFalse();
        }

        return true;
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool IsAllowed_MappingIPv4ToIPv6_PreservesClassification(
        byte first,
        byte second,
        byte third,
        byte fourth,
        bool applyStricterSet,
        bool relaxStricterSet)
    {
        var native = new IPAddress([first, second, third, fourth]);
        var mapped = native.MapToIPv6();

        var nativeAllowed = OutboundConnectAddressPolicy.IsAllowed(native, applyStricterSet, relaxStricterSet);
        var mappedAllowed = OutboundConnectAddressPolicy.IsAllowed(mapped, applyStricterSet, relaxStricterSet);

        return nativeAllowed == mappedAllowed;
    }
}
