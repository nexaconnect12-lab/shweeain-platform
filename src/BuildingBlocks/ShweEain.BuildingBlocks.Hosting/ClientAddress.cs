using System.Net;
using System.Net.Sockets;

namespace ShweEain.BuildingBlocks.Hosting;

/// <summary>Who a limit counts when nobody is signed in.</summary>
public static class ClientAddress
{
    /// <summary>
    /// The IPv4 address, or the /64 prefix of an IPv6 address: one home or device holds a whole /64 and could change its
    /// address at will. Behind a proxy this is the proxy unless <c>Proxy:TrustedNetworks</c> is set; the website names
    /// its visitors the same way (K-85). Null when the connection has no address.
    /// </summary>
    public static string? Key(IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes).ToString();
    }
}
