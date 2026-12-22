using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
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
            McpAddress.Remote("mcp.example.com", Ada)
        );
        Assert.Equal(
            "https://mcp.example.com/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22",
            McpAddress.Remote("MCP.Example.com", Ada)
        );
        Assert.Equal(
            "/.well-known/oauth-protected-resource/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22",
            McpAddress.MetadataPath(Ada)
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("not a host.example.com")]
    public void NoAddressIsOfferedWithoutATunnelHostname(string? hostname) =>
        Assert.Null(McpAddress.Remote(hostname, Ada));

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
    public async Task AMemberSeesTheirOwnAddressAndNeverTheOwnersKey()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var keys = new McpKeyStore(folder.FullName);
            keys.Issue(new([McpScopes.PlanningRead], null), default);
            var oauth = new OAuthOptions { Enabled = true };

            var owner = await new GetMcpAccessQueryHandler(
                keys,
                oauth,
                new TestUser(OwnerUser.OwnerId)
            ).Handle(new GetMcpAccessQuery(), default);
            Assert.True(owner.Enabled);
            Assert.Equal([McpScopes.PlanningRead], owner.Scopes);
            Assert.NotNull(owner.KeyId);

            var member = await new GetMcpAccessQueryHandler(keys, oauth, new TestUser(Ada)).Handle(
                new GetMcpAccessQuery(),
                default
            );
            Assert.False(member.Enabled);
            Assert.Empty(member.Scopes);
            Assert.Null(member.KeyId);
            Assert.False(member.StaticKeyEnabled);
            Assert.True(member.OAuthEnabled);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
