using System.Net;
using DayByDay.Api.Host.Configuration;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Which address a public OAuth request is counted under. Only the connector can name it, and only through the
// header it sets. Everything else is counted under the address of the connection.
public sealed class OAuthClientAddressTests
{
    private const string Public = "daybyday.example.test";
    private const string Machine = "mcp.example.test";

    private static DefaultHttpContext Request(string peer, int localPort, string? reported)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Connection.LocalPort = localPort;
        if (reported != null)
        {
            context.Request.Headers["CF-Connecting-IP"] = reported;
        }
        return context;
    }

    [Fact]
    public async Task TheReportedAddressCountsOnlyWhenTheConnectorReportsIt()
    {
        var ingress = new McpIngress(Machine, Public);
        // The connector is a loopback peer on its own listener without Docker, and it reports the caller.
        Assert.Equal("198.51.100.7", await ingress.ClientAddress(Request("127.0.0.1", 8082, "198.51.100.7")));
        // A peer that is not the connector can send the same header and is counted under its own address.
        Assert.Equal(
            "203.0.113.9",
            await ingress.ClientAddress(Request("203.0.113.9", 8082, "198.51.100.7"))
        );
        // A connector that sends no usable header leaves only the connection to count.
        Assert.Equal("127.0.0.1", await ingress.ClientAddress(Request("127.0.0.1", 8082, null)));
        Assert.Equal("127.0.0.1", await ingress.ClientAddress(Request("127.0.0.1", 8082, "not-an-address")));
    }

    [Fact]
    public async Task AHeaderOnTheLocalListenerIsNeverTrusted()
    {
        var ingress = new McpIngress(Machine, Public);
        Assert.Equal("127.0.0.1", await ingress.ClientAddress(Request("127.0.0.1", 7443, "198.51.100.7")));
        Assert.Equal(
            "203.0.113.9",
            await ingress.ClientAddress(Request("203.0.113.9", 7443, "198.51.100.7"))
        );
    }

    [Fact]
    public async Task AnInstallationWithoutATunnelCountsTheConnection()
    {
        var ingress = new McpIngress(null);
        Assert.Equal(
            "203.0.113.9",
            await ingress.ClientAddress(Request("203.0.113.9", 7443, "198.51.100.7"))
        );
    }

    [Fact]
    public async Task AnIPv6CallerCountsAsItsSlash64AndMappedIPv4AsIPv4()
    {
        var ingress = new McpIngress(Machine, Public);
        var first = await ingress.ClientAddress(
            Request("127.0.0.1", 8082, "2001:db8:1:2:aaaa:bbbb:cccc:dddd")
        );
        var second = await ingress.ClientAddress(
            Request("127.0.0.1", 8082, "2001:db8:1:2:1111:2222:3333:4444")
        );
        Assert.Equal("2001:db8:1:2::/64", first);
        Assert.Equal(first, second);
        Assert.NotEqual(first, await ingress.ClientAddress(Request("127.0.0.1", 8082, "2001:db8:1:3::1")));
        Assert.Equal(
            "198.51.100.7",
            await ingress.ClientAddress(Request("127.0.0.1", 8082, "::ffff:198.51.100.7"))
        );
    }
}
