using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed class McpAddressTests
{
    private static readonly Guid Ada = new("6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22");

    [Fact]
    public void AnAddressIsTheHostnameAndTheCanonicalUserId()
    {
        Assert.Equal("/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22", McpAddress.Path(Ada));
        Assert.Equal(
            "https://mcp.example.com/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22",
            new OAuthOptions { Issuer = "https://mcp.example.com" }.ResourceFor(Ada)
        );
        Assert.Equal(
            "/.well-known/oauth-protected-resource/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22",
            McpAddress.MetadataPath(Ada)
        );
    }

    [Fact]
    public void OnlyTheCanonicalLowerCaseFormNamesAUser()
    {
        Assert.True(McpAddress.TryParse(McpAddress.Path(Ada), out var user));
        Assert.Equal(Ada, user);
        Assert.True(McpAddress.TryParseMetadata(McpAddress.MetadataPath(Ada), out user));
        Assert.Equal(Ada, user);
        foreach (
            var path in new string?[]
            {
                null,
                "",
                "/",
                "/api/mcp",
                McpAddress.Path(Ada).ToUpperInvariant(),
                "/" + Ada.ToString("N"),
                "/{" + Ada + "}",
                "/(" + Ada + ")",
                McpAddress.Path(Ada) + "/",
                McpAddress.Path(Ada) + "?x=1",
                "/ " + Ada,
                McpAddress.Path(Guid.Empty)[..^1],
                Ada.ToString("D"),
            }
        )
        {
            Assert.False(McpAddress.TryParse(path, out _), path);
        }
        foreach (
            var path in new string?[]
            {
                null,
                McpAddress.MetadataPrefix,
                McpAddress.MetadataPrefix + Ada.ToString("N"),
                McpAddress.MetadataPrefix + Ada.ToString("D").ToUpperInvariant(),
                McpAddress.MetadataPrefix + Ada + "/",
                "/.well-known/oauth-protected-resource",
            }
        )
        {
            Assert.False(McpAddress.TryParseMetadata(path, out _), path);
        }
    }

    [Fact]
    public async Task EveryUserIsToldTheirAddressAndWhetherAssistantsCanConnect()
    {
        foreach (var enabled in new[] { true, false })
        {
            var access = await new GetMcpAccessQueryHandler(
                new OAuthOptions { Enabled = enabled },
                new TestUser(Ada)
            ).Handle(new GetMcpAccessQuery(), default);
            Assert.Equal(enabled, access.OAuthEnabled);
            // Without an MCP hostname the address is the one on this computer.
            Assert.Equal("https://localhost:7443" + McpAddress.Path(Ada), access.Address);
        }
    }
}
