using System.Net;
using System.Net.Sockets;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Checks whether a datagram came from the endpoint a request was sent to.
/// </summary>
internal static class UdpSource
{
    internal static bool Matches(IPEndPoint target, EndPoint source)
    {
        if (source is not IPEndPoint actual || actual.Port != target.Port)
        {
            return false;
        }

        var expected = Normalize(target.Address);

        // Such a target never appears as the source address of an answer.
        if (expected.Equals(IPAddress.Any) || expected.Equals(IPAddress.IPv6Any) || expected.Equals(IPAddress.Broadcast) || IsMulticast(expected))
        {
            return true;
        }

        // Compare the bytes, because the scope of a link-local address is often left out of the target.
        return expected.GetAddressBytes().AsSpan().SequenceEqual(Normalize(actual.Address).GetAddressBytes());
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static bool IsMulticast(IPAddress address)
        => address.IsIPv6Multicast || (address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] is >= 224 and < 240);
}
