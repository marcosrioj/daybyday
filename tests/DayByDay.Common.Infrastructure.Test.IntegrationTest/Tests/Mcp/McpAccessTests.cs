using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed class McpAccessTests
{
    private const string Host = "mcp.example.com";
    private const string Address = "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22";

    [Fact]
    public void AllThirteenScopesCanBeGrantedTogetherButRemainDistinct()
    {
        string[] scopes =
        [
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.ActivityRead,
            McpScopes.ActivityWrite,
            McpScopes.MemoryRead,
            McpScopes.MemoryWrite,
            McpScopes.EmailRead,
            McpScopes.EmailSend,
            McpScopes.Reprocess,
            McpScopes.EmailWrite,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend,
        ];
        Assert.True(McpScopes.IsValid(scopes));
        Assert.True(McpScopes.IsValid([McpScopes.EmailRead]));
        Assert.False(McpScopes.IsValid([.. scopes, McpScopes.EmailRead]));
        Assert.False(McpScopes.IsValid([McpScopes.MemoryRead, McpScopes.MemoryRead]));
        Assert.False(McpScopes.IsValid(["memory:admin"]));
        Assert.False(McpScopes.IsValid(["planning:read", "automation:write"]));
        Assert.False(McpScopes.IsValid(["mail:admin"]));
        Assert.False(McpScopes.IsValid(["sms:admin"]));
    }

    [Fact]
    public async Task OnlyTheUsersOwnTokenAtTheirOwnAddressIsAcceptedAndEveryRequestChecksAgain()
    {
        var oauth = new FakeOAuth();
        await using var services = new ServiceCollection()
            .AddSingleton<IOAuthService>(oauth)
            .BuildServiceProvider();
        async Task<Guid> Validate(string? authorization, Guid? address)
        {
            var context = new DefaultHttpContext { RequestServices = services };
            var request = context.Request;
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Headers.Authorization = authorization;
            request.Body = new MemoryStream("""{"method":"tools/list"}"""u8.ToArray());
            if (address != null)
            {
                context.Items[McpAddress.ItemKey] = address.Value;
            }
            await McpAccess.Validate(request, default);
            return RequestUser.Of(context.User)!.Value;
        }
        async Task Denied(string? authorization, Guid? address)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => Validate(authorization, address));
            Assert.Equal(401, error.Status);
        }

        var token = oauth.Issue(McpScopes.ActivityRead);
        // The request acts for the user the address and the token name together.
        Assert.Equal(oauth.User, await Validate("Bearer " + token, oauth.User));
        await Denied("Bearer " + token, Guid.NewGuid());
        await Denied("Bearer " + token, null);
        await Denied(null, oauth.User);
        await Denied("Basic " + token, oauth.User);
        await Denied("Bearer " + new string('e', 64), oauth.User);
        await Denied("Bearer " + token.ToUpperInvariant() + "0", oauth.User);
        oauth.RevokeAll();
        await Denied("Bearer " + token, oauth.User);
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
        Assert.True(ActivityDetail.Valid("Moved a task after the user confirmed the new due date."));
    }

    [Theory]
    [InlineData(8081, Address)]
    [InlineData(8082, Address)]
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
    [InlineData(8081, "POST", "/", "/")]
    [InlineData(8082, "POST", McpAccess.Path, McpAccess.Path)]
    [InlineData(8443, "GET", "/", "/")]
    [InlineData(8081, "GET", "/", "/")]
    [InlineData(8082, "POST", "/", "/?name=value")]
    [InlineData(8081, "POST", "/", "/%2e/")]
    [InlineData(8082, "POST", "/api/mcp", "/api/mcp?query=1")]
    [InlineData(8082, "POST", "/api/mcp/", "/api/mcp/")]
    [InlineData(8081, "POST", "/api/session", "/api/session")]
    [InlineData(8081, "GET", Address, Address)]
    [InlineData(
        8081,
        "POST",
        "/6F1C0F5E-2B7A-4D49-9A43-0D9B8A6C1E22",
        "/6F1C0F5E-2B7A-4D49-9A43-0D9B8A6C1E22"
    )]
    [InlineData(8082, "POST", Address + "/", Address + "/")]
    [InlineData(8082, "POST", Address, Address + "?name=value")]
    [InlineData(
        8081,
        "POST",
        "/{6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22}",
        "/{6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22}"
    )]
    [InlineData(8081, "POST", "/6f1c0f5e2b7a4d499a430d9b8a6c1e22", "/6f1c0f5e2b7a4d499a430d9b8a6c1e22")]
    [InlineData(8081, "POST", Address, "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e2%32")]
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
    [InlineData(8081, Address)]
    [InlineData(8082, Address)]
    [InlineData(7443, Address)]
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
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyAUserAddressAnswersWithAnOAuthChallenge(bool address)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = address ? McpAccess.Path : "/api/session";
        var user = Guid.Parse(Address[1..]);
        if (address)
        {
            context.Items[McpAddress.ItemKey] = user;
        }
        var middleware = new ApiErrorHandlingMiddleware(_ => throw ApiErrorException.Denied);
        context.RequestServices = new ServiceCollection()
            .AddSingleton(
                new OAuthOptions { Issuer = "https://" + Host, AuthorizeBase = "https://day.example.com" }
            )
            .BuildServiceProvider();
        await middleware.InvokeAsync(context, new RequestCorrelation());
        Assert.Equal(401, context.Response.StatusCode);
        var challenge = context.Response.Headers.WWWAuthenticate.SingleOrDefault();
        if (address)
        {
            Assert.Contains($"https://{Host}{McpAddress.MetadataPath(user)}", challenge);
        }
        else
        {
            Assert.Null(challenge);
        }
    }
}
