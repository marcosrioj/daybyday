using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed class McpAccessTests
{
    private const string Host = "mcp.example.com";
    private const string OwnerAddress = "/00000000-0000-4000-8000-0000000d4b01";
    private const string MemberAddress = "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22";

    [Fact]
    public void AllNineScopesCanBeGrantedTogetherButRemainDistinct()
    {
        string[] scopes =
        [
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.ActivityRead,
            McpScopes.ActivityWrite,
            McpScopes.KnowledgeRead,
            McpScopes.KnowledgeWrite,
            McpScopes.MailRead,
            McpScopes.MailSend,
            McpScopes.MailWrite,
        ];
        Assert.True(McpScopes.IsValid(scopes));
        Assert.True(McpScopes.IsValid([McpScopes.MailRead]));
        Assert.False(McpScopes.IsValid([.. scopes, McpScopes.MailRead]));
        Assert.False(McpScopes.IsValid([McpScopes.KnowledgeRead, McpScopes.KnowledgeRead]));
        Assert.False(McpScopes.IsValid(["knowledge:admin"]));
        Assert.False(McpScopes.IsValid(["planning:read", "automation:write"]));
        Assert.False(McpScopes.IsValid(["mail:admin"]));
    }

    [Fact]
    public async Task ReadsOnlyAValidScopedKeyAndChecksForRevocationOnEveryRequest()
    {
        var folder = Directory.CreateTempSubdirectory();
        var file = Path.Combine(folder.FullName, "mcp.json");
        var key = new string('f', 64);
        await using var services = new ServiceCollection()
            .AddSingleton(new McpKeyStore(folder.FullName))
            .BuildServiceProvider();
        try
        {
            Task Validate(string authorization)
            {
                var context = new DefaultHttpContext { RequestServices = services };
                var request = context.Request;
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Headers.Authorization = authorization;
                request.Body = new MemoryStream("""{"method":"tools/list"}"""u8.ToArray());
                return McpAccess.Validate(request, default);
            }

            var bearer = "Bearer " + key;
            if (OperatingSystem.IsWindows())
            {
                return;
            }

            await Assert.ThrowsAsync<ApiErrorException>(() => Validate(bearer));
            foreach (
                var scopes in new[]
                {
                    new[] { "planning:write", "planning:write" },
                    new[] { "today:read" },
                    new[] { "automation:read" },
                    new[] { "automation:write", "knowledge:read", "unknown:write" },
                    new[] { "automation:read", "automation:read", "planning:write" },
                    Array.Empty<string>(),
                }
            )
            {
                File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new { key, scopes }));
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                await Assert.ThrowsAsync<ApiErrorException>(() => Validate(bearer));
            }
            var legacy = new
            {
                key,
                scopes = new[] { "automation:read", McpScopes.ActivityRead, "automation:write" },
            };
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(legacy));
            var store = services.GetRequiredService<McpKeyStore>();
            Assert.Equal([McpScopes.ActivityRead], store.Status(null).Scopes);
            Assert.Equal([McpScopes.ActivityRead], store.Authenticate(key));
            await Validate(bearer);
            await Assert.ThrowsAsync<ApiErrorException>(() => Validate("Bearer " + new string('e', 64)));
            await Assert.ThrowsAsync<ApiErrorException>(() => Validate("Basic " + key));
            await Assert.ThrowsAsync<ApiErrorException>(() => Validate("Bearer " + key.ToUpperInvariant()));
            File.WriteAllText(file, "{");
            await Assert.ThrowsAsync<ApiErrorException>(() => Validate(bearer));
            File.Delete(file);
            await Assert.ThrowsAsync<ApiErrorException>(() => Validate(bearer));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void KeyStoreRequiresMatchingRevisionAndPrivateFiles()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var keys = new McpKeyStore(folder.FullName);
            var file = Path.Combine(folder.FullName, "mcp.json");
            Assert.False(keys.Status(null).Enabled);
            var token = keys.Issue(new([McpScopes.ActivityRead], null), default);
            var current = keys.Status(McpAddress.Remote(Host, OwnerUser.OwnerId));
            Assert.Equal($"https://mcp.example.com/{OwnerUser.OwnerId}", current.RemoteEndpoint);
            Assert.DoesNotContain(token, System.Text.Json.JsonSerializer.Serialize(current));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal([McpScopes.ActivityRead], keys.Authenticate(token));
            Assert.Throws<ApiErrorException>(() =>
                keys.Issue(new([McpScopes.KnowledgeWrite], null), default)
            );
            var next = keys.Issue(new([McpScopes.PlanningRead], current.KeyId), default);
            Assert.Throws<ApiErrorException>(() => keys.Authenticate(token));
            Assert.Throws<ApiErrorException>(() => keys.Revoke(current.KeyId!, default));
            File.SetUnixFileMode(
                file,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead
            );
            Assert.Throws<ApiErrorException>(() => keys.Authenticate(next));
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.True(keys.Revoke(keys.Status(null).KeyId!, default));
            Assert.False(File.Exists(file));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("Bearer SYNTHETIC")]
    [InlineData("access_token=sample")]
    [InlineData("client_secret: example")]
    [InlineData("ya29.example")]
    [InlineData("GOCSPX-example")]
    [InlineData("sk-proj-example")]
    [InlineData("github_pat_example")]
    [InlineData("apiKey: example")]
    public void RejectsEmptyDetailsAndRecognizableCredentials(string value)
    {
        Assert.False(ActivityDetail.Valid(value));
        Assert.False(ActivityDetail.Valid(new string('f', 64)));
        Assert.False(ActivityDetail.Valid(new string('x', 2001)));
        Assert.True(ActivityDetail.Valid("Moved a task after the owner confirmed the new due date."));
    }

    [Theory]
    [InlineData(8081, "/")]
    [InlineData(8082, "/")]
    [InlineData(8081, McpAccess.Path)]
    [InlineData(8082, McpAccess.Path)]
    [InlineData(8081, OwnerAddress)]
    [InlineData(8082, MemberAddress)]
    public async Task MissingOrChangedConfigurationRejectsPreviouslyValidRequests(int port, string target)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, null, "MCP"));
        context.Connection.LocalPort = port;
        context.Request.Method = HttpMethods.Post;
        context.Request.Host = new HostString(Host);
        context.Request.Path = target;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = target;
        context.Request.Headers["CF-Connecting-IP"] = "192.0.2.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        await McpIngress.RouteConnector(context, _ => Task.CompletedTask);
        Assert.Equal(McpAccess.Path, context.Request.Path.Value);
        Assert.Equal(target, context.Features.Get<IHttpRequestFeature>()!.RawTarget);
        Assert.Equal(IngressRoute.Machine, await new McpIngress(Host).Validate(context));
        await Assert.ThrowsAsync<ApiErrorException>(async () => await new McpIngress(null).Validate(context));
        await Assert.ThrowsAsync<ApiErrorException>(async () =>
            await new McpIngress("other.example.com").Validate(context)
        );

        context.Connection.LocalPort = 8443;
        context.Request.Host = new HostString("localhost", 7443);
        await Assert.ThrowsAsync<ApiErrorException>(async () => await new McpIngress(Host).Validate(context));
    }

    [Theory]
    [InlineData(7443, "POST", "/", "/")]
    [InlineData(8443, "GET", "/", "/")]
    [InlineData(8081, "GET", "/", "/")]
    [InlineData(8082, "POST", "/", "/?name=value")]
    [InlineData(8081, "POST", "/", "/%2e/")]
    [InlineData(8082, "POST", "/api/mcp", "/api/mcp?query=1")]
    [InlineData(8082, "POST", "/api/mcp/", "/api/mcp/")]
    [InlineData(8081, "POST", "/api/session", "/api/session")]
    [InlineData(8081, "GET", MemberAddress, MemberAddress)]
    [InlineData(
        8081,
        "POST",
        "/6F1C0F5E-2B7A-4D49-9A43-0D9B8A6C1E22",
        "/6F1C0F5E-2B7A-4D49-9A43-0D9B8A6C1E22"
    )]
    [InlineData(8082, "POST", MemberAddress + "/", MemberAddress + "/")]
    [InlineData(8082, "POST", MemberAddress, MemberAddress + "?name=value")]
    [InlineData(
        8081,
        "POST",
        "/{6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22}",
        "/{6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22}"
    )]
    [InlineData(8081, "POST", "/6f1c0f5e2b7a4d499a430d9b8a6c1e22", "/6f1c0f5e2b7a4d499a430d9b8a6c1e22")]
    [InlineData(8081, "POST", MemberAddress, "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e2%32")]
    public async Task RejectsForwardedLocalRequestsAndUnexpectedConnectorTargets(
        int port,
        string method,
        string path,
        string target
    )
    {
        var context = new DefaultHttpContext();
        context.Connection.LocalPort = port;
        context.Request.Method = method;
        context.Request.Host = new HostString(Host);
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = target;
        context.Request.Headers["CF-Connecting-IP"] = "192.0.2.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, null, "MCP"));

        await McpIngress.RouteConnector(context, _ => Task.CompletedTask);

        Assert.Equal(path, context.Request.Path.Value);
        await Assert.ThrowsAsync<ApiErrorException>(async () => await new McpIngress(Host).Validate(context));
    }

    [Theory]
    [InlineData(8081, OwnerAddress)]
    [InlineData(8082, MemberAddress)]
    [InlineData(7443, MemberAddress)]
    public async Task AUserAddressReachesTheEndpointAndNamesItsUser(int port, string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.LocalPort = port;
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = address;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = address;

        await McpIngress.RouteConnector(context, _ => Task.CompletedTask);

        Assert.Equal(McpAccess.Path, context.Request.Path.Value);
        Assert.Equal(Guid.Parse(address[1..]), McpAccess.AddressUser(context));
    }

    [Theory]
    [InlineData(8081, "/")]
    [InlineData(8082, McpAccess.Path)]
    [InlineData(7443, McpAccess.Path)]
    public async Task TheLegacyAddressesNameNoUserAndSoBelongToTheOwner(int port, string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.LocalPort = port;
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = address;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = address;

        await McpIngress.RouteConnector(context, _ => Task.CompletedTask);

        Assert.Null(McpAccess.AddressUser(context));
    }

    [Theory]
    [InlineData("/api/mcp", "Bearer realm=\"DayByDay\"")]
    [InlineData("/api/mcp-access", null)]
    [InlineData("/api/session", null)]
    public async Task OnlyTheMcpTransportReturnsABearerChallenge(string path, string? expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var middleware = new ApiErrorHandlingMiddleware(_ => throw ApiErrorException.Denied);
        await middleware.InvokeAsync(context, new RequestCorrelation());
        Assert.Equal(401, context.Response.StatusCode);
        Assert.Equal(expected, context.Response.Headers.WWWAuthenticate.SingleOrDefault());
    }
}
