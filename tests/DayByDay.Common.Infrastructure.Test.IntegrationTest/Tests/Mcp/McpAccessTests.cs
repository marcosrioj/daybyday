using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Persistence.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed class McpAccessTests
{
    private const string Host = "mcp.example.com";

    [Theory]
    [InlineData("items_list")]
    [InlineData("item_history")]
    [InlineData("item_create")]
    [InlineData("item_update")]
    public async Task ExistingPlanningGrantsCannotReadOrWriteGoogleTasks(string tool)
    {
        var grant = new Grant(
            Guid.NewGuid(),
            "fixture",
            [McpScopes.PlanningRead, McpScopes.PlanningWrite],
            DateTimeOffset.UnixEpoch,
            null
        );
        var request = new DefaultHttpContext().Request;
        request.Method = "POST";
        request.ContentType = "application/json";
        request.Body = new MemoryStream(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                new { method = "tools/call", @params = new { name = tool } }
            )
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            McpAccess.Validate(request, grant, default)
        );
        Assert.Equal(403, error.Status);
    }

    [Fact]
    public void GrantLifetimeIncludesCreationAndExcludesExpiry()
    {
        var created = DateTimeOffset.UnixEpoch;
        var grant = new Grant(Guid.NewGuid(), "fixture", [McpScopes.TodayRead], created, created.AddDays(1));
        Assert.False(grant.IsActive(created.AddTicks(-1)));
        Assert.True(grant.IsActive(created));
        Assert.True(grant.IsActive(created.AddDays(1).AddTicks(-1)));
        Assert.False(grant.IsActive(created.AddDays(1)));
        Assert.True((grant with { ExpiresUtc = null }).IsActive(created.AddYears(1)));
    }

    [Fact]
    public void MissingOrChangedConfigurationRejectsPreviouslyValidRequests()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, null, "MCP"));
        context.Connection.LocalPort = 8081;
        context.Request.Method = HttpMethods.Post;
        context.Request.Host = new HostString(Host);
        context.Request.Path = McpAccess.Path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = McpAccess.Path;
        context.Request.Headers["CF-Connecting-IP"] = "192.0.2.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        Assert.True(new McpIngress(Host).Validate(context));
        Assert.Throws<ApiErrorException>(() => new McpIngress(null).Validate(context));
        Assert.Throws<ApiErrorException>(() => new McpIngress("other.example.com").Validate(context));

        context.Connection.LocalPort = 8443;
        context.Request.Host = new HostString("localhost", 7443);
        Assert.Throws<ApiErrorException>(() => new McpIngress(Host).Validate(context));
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
