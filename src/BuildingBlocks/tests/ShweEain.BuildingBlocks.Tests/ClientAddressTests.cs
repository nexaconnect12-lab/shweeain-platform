using System.Net;
using ShweEain.BuildingBlocks.Hosting;

namespace ShweEain.BuildingBlocks.Tests;

/// <summary>Phase 14 security review M3: limits for people who are not signed in go by client; IPv6 clients are grouped per /64.</summary>
public sealed class ClientAddressTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::")]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2::")]
    public void Client_key_is_the_ipv4_address_or_the_ipv6_slash_64(string address, string expected) =>
        Assert.Equal(expected, ClientAddress.Key(IPAddress.Parse(address)));

    [Fact]
    public void No_address_means_no_limit_key() => Assert.Null(ClientAddress.Key(null));
}
