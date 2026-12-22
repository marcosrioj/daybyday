using System.Security.Cryptography;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Mail.Business.Message;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class SessionMiddlewareTests
{
    private const string Host = "localhost:7443";
    private readonly McpIngress ingress = new(null);

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public async Task OnlyTopLevelRedirectAndHomeTolerateCrossSiteNavigation()
    {
        var callback = Navigation(SessionCookies.Callback);
        await Invoke(callback);
        await Invoke(Navigation("/"));
        await Rejected(Navigation("/api/session"), 403);
        callback.Request.Headers["Sec-Fetch-Dest"] = "iframe";
        await Rejected(callback, 403);
        await Invoke(Request("/api/activity"));
        await Invoke(Request("/api/openapi/v1.json"));
        await Invoke(Request("/api/planning/google-tasks"));
        await Invoke(Request("/api/planning/calendar"));
        await Invoke(Request("/api/session"));
    }

    [Theory]
    [InlineData("/api/session/login", "POST")]
    [InlineData("/api/session/setup", "POST")]
    [InlineData("/api/session/logout", "POST")]
    [InlineData("/api/session/google", "POST")]
    [InlineData("/api/session/google", "DELETE")]
    [InlineData("/api/mcp-access", "POST")]
    [InlineData("/api/mcp-access", "DELETE")]
    [InlineData("/api/planning/calendar", "POST")]
    [InlineData("/api/activity", "POST")]
    [InlineData("/api/backups", "POST")]
    [InlineData("/api/backups/upload", "POST")]
    [InlineData("/api/backups/11111111-1111-1111-1111-111111111111/restore", "POST")]
    [InlineData("/api/questions", "POST")]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "PUT")]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "DELETE")]
    [InlineData("/api/questions/tags/11111111-1111-1111-1111-111111111111", "PUT")]
    [InlineData("/api/questions/tags/11111111-1111-1111-1111-111111111111", "DELETE")]
    [InlineData("/api/mail/messages", "POST")]
    [InlineData("/api/mail/settings", "PUT")]
    [InlineData("/api/mail/notifications/read", "PUT")]
    [InlineData("/api/mail/watch", "POST")]
    [InlineData("/api/openai/chatgpt/connect", "POST")]
    [InlineData("/api/openai/settings", "PUT")]
    [InlineData("/api/openai/chatgpt", "DELETE")]
    [InlineData("/api/openai/platform/key", "PUT")]
    [InlineData("/api/openai/platform/key", "DELETE")]
    public async Task BrowserWritesRequireExactOriginAndCsrf(string path, string method)
    {
        var context = Request(path, method);
        await Rejected(context, 403);
        context.Request.Headers.Origin = "https://" + Host;
        await Rejected(context, 403);
        var anti = RandomToken();
        context.Request.Headers.Cookie = $"{SessionCookies.Anti}={anti}";
        context.Request.Headers["X-CSRF"] = RandomToken();
        await Rejected(context, 403);
        context.Request.Headers["X-CSRF"] = anti;
        await Invoke(context);
        context.Request.Headers.Origin = "https://planner.example.test";
        await Rejected(context, 403);
        context.Request.Headers.Origin = "https://" + Host;
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        await Rejected(context, 403);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/session")]
    [InlineData("/api/session/google/callback")]
    [InlineData("/api/activity")]
    [InlineData("/api/questions")]
    [InlineData("/api/questions/tags")]
    [InlineData("/api/questions/tags/11111111-1111-1111-1111-111111111111")]
    [InlineData("/api/mcp-access")]
    [InlineData("/api/planning/calendar")]
    [InlineData("/api/mail")]
    [InlineData("/api/mail/messages")]
    [InlineData("/api/openai")]
    public async Task NoBrowserRouteOnTheTunnelOrForwardedLocalListener(string path)
    {
        var forwarded = Request(path);
        forwarded.Request.Headers["CF-Visitor"] = "test";
        await Rejected(forwarded, 403);
        var foreign = Request(path);
        foreign.Request.Host = new HostString("planner.example.test");
        await Rejected(foreign, 403);
        var connector = Request(path, "POST");
        connector.Request.Host = new HostString("planner.example.test");
        connector.Request.Headers["CF-Connecting-IP"] = "192.0.2.1";
        connector.Request.Headers["X-Forwarded-Proto"] = "https";
        var middleware = new LocalAccessMiddleware(
            _ => Task.CompletedTask,
            new McpIngress("planner.example.test")
        );
        foreach (var port in new[] { 8081, 8082 })
        {
            connector.Connection.LocalPort = port;
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => middleware.InvokeAsync(connector));
            Assert.Equal(403, error.Status);
        }
    }

    [Fact]
    public async Task GmailPushIsReachableOnlyThroughTheConnectorWithItsExactTarget()
    {
        var reached = 0;
        var middleware = new LocalAccessMiddleware(
            _ =>
            {
                reached++;
                return Task.CompletedTask;
            },
            new McpIngress("planner.example.test")
        );
        DefaultHttpContext Push(string target = MailPush.Path, string method = "POST")
        {
            var context = Request(target.Split('?')[0], method);
            context.Request.QueryString = target.Contains('?')
                ? new QueryString(target[target.IndexOf('?')..])
                : default;
            context.Features.Get<IHttpRequestFeature>()!.RawTarget = target;
            context.Request.Host = new HostString("planner.example.test");
            context.Request.Headers["CF-Connecting-IP"] = "192.0.2.1";
            context.Request.Headers["X-Forwarded-Proto"] = "https";
            context.Request.Headers.Authorization = "Bearer synthetic.oidc.token";
            context.Connection.LocalPort = 8081;
            return context;
        }

        await middleware.InvokeAsync(Push());
        Assert.Equal(1, reached);

        var cookie = Push();
        cookie.Request.Headers.Cookie = "session=1";
        var origin = Push();
        origin.Request.Headers.Origin = "https://other.example.test";
        foreach (
            var rejected in new[]
            {
                Push(MailPush.Path + "?debug=1"),
                Push(MailPush.Path + "/"),
                Push("/API/mail/push"),
                Push(method: "GET"),
                cookie,
                origin,
            }
        )
        {
            Assert.Equal(
                403,
                (await Assert.ThrowsAsync<ApiErrorException>(() => middleware.InvokeAsync(rejected))).Status
            );
        }

        // The local listener never serves the push route, even with a bearer or browser CSRF.
        var local = Request(MailPush.Path, "POST");
        local.Request.Headers.Authorization = "Bearer synthetic.oidc.token";
        await Rejected(local, 401);
        var browser = Request(MailPush.Path, "POST");
        browser.Request.Headers.Origin = "https://" + Host;
        var anti = RandomToken();
        browser.Request.Headers.Cookie = $"{SessionCookies.Anti}={anti}";
        browser.Request.Headers["X-CSRF"] = anti;
        await Rejected(browser, 401);
        Assert.Equal(1, reached);
    }

    [Theory]
    [InlineData("GET", McpScopes.ActivityRead, 200)]
    [InlineData("POST", McpScopes.ActivityWrite, 200)]
    [InlineData("GET", McpScopes.ActivityWrite, 403)]
    [InlineData("POST", McpScopes.ActivityRead, 403)]
    [InlineData("GET", McpScopes.PlanningRead, 403)]
    [InlineData("POST", McpScopes.PlanningWrite, 403)]
    [InlineData("PUT", McpScopes.ActivityWrite, 401)]
    [InlineData("DELETE", McpScopes.ActivityWrite, 401)]
    public async Task LocalActivityRequiresTheExactBearerScope(string method, string scope, int status)
    {
        using var key = new LocalApiKey(scope);
        var context = key.RequestFor(method);
        if (status == 200)
        {
            await Invoke(context);
            key.Revoke();
            await Rejected(context, 401);
        }
        else
        {
            await Rejected(context, status);
        }
    }

    [Theory]
    [InlineData("/api/questions", "GET", McpScopes.KnowledgeRead, 200)]
    [InlineData("/api/questions", "POST", McpScopes.KnowledgeWrite, 200)]
    [InlineData("/api/questions/tags", "GET", McpScopes.KnowledgeRead, 200)]
    [InlineData("/api/questions/tags", "GET", McpScopes.KnowledgeWrite, 403)]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "GET",
        McpScopes.KnowledgeRead,
        200
    )]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "GET",
        McpScopes.KnowledgeWrite,
        403
    )]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "PUT",
        McpScopes.KnowledgeWrite,
        200
    )]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "PUT",
        McpScopes.KnowledgeRead,
        403
    )]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "DELETE",
        McpScopes.KnowledgeWrite,
        200
    )]
    [InlineData(
        "/api/questions/tags/11111111-1111-1111-1111-111111111111",
        "DELETE",
        McpScopes.KnowledgeRead,
        403
    )]
    [InlineData("/api/questions/tags/other", "GET", McpScopes.KnowledgeRead, 401)]
    [InlineData("/api/questions", "POST", McpScopes.KnowledgeRead, 403)]
    [InlineData("/api/questions", "GET", McpScopes.ActivityRead, 403)]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "GET", McpScopes.KnowledgeRead, 200)]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "PUT", McpScopes.KnowledgeWrite, 200)]
    [InlineData(
        "/api/questions/11111111-1111-1111-1111-111111111111",
        "DELETE",
        McpScopes.KnowledgeRead,
        403
    )]
    [InlineData("/api/questions/other", "GET", McpScopes.KnowledgeRead, 401)]
    [InlineData("/api/questions/tags", "POST", McpScopes.KnowledgeWrite, 401)]
    [InlineData("/api/questions", "DELETE", McpScopes.KnowledgeWrite, 401)]
    [InlineData("/api/activity", "GET", McpScopes.KnowledgeRead, 403)]
    [InlineData("/api/mcp-access", "GET", McpScopes.KnowledgeRead, 401)]
    public async Task KnowledgeScopesAreLimitedToLocalQuestionOperations(
        string path,
        string method,
        string scope,
        int expected
    )
    {
        using var key = new LocalApiKey(scope);
        var context = key.RequestFor(method);
        context.Request.Path = path;
        if (expected == 200)
        {
            await Invoke(context);
            context.Request.Headers.Origin = "https://" + Host;
            await Rejected(context, 401);
        }
        else
        {
            await Rejected(context, expected);
        }
    }

    [Theory]
    [InlineData("/api/mail/messages", "POST", McpScopes.MailSend, 200)]
    [InlineData("/api/mail/messages", "POST", McpScopes.PlanningWrite, 403)]
    [InlineData("/api/mail/messages", "GET", McpScopes.MailSend, 401)]
    [InlineData("/api/mail/settings", "PUT", McpScopes.MailSend, 401)]
    [InlineData("/api/mail/watch", "POST", McpScopes.MailSend, 401)]
    [InlineData("/api/mail/notifications", "GET", McpScopes.MailRead, 401)]
    [InlineData("/api/mail/notifications/read", "PUT", McpScopes.MailWrite, 401)]
    [InlineData("/api/mail/push", "POST", McpScopes.MailSend, 401)]
    [InlineData("/api/openai/settings", "PUT", McpScopes.MailSend, 401)]
    [InlineData("/api/openai/platform/key", "PUT", McpScopes.MailSend, 401)]
    public async Task MailKeysCanOnlySendMessagesLocally(
        string path,
        string method,
        string scope,
        int expected
    )
    {
        using var key = new LocalApiKey(scope);
        var context = key.RequestFor(method);
        context.Request.Path = path;
        if (expected == 200)
        {
            await Invoke(context);
        }
        else
        {
            await Rejected(context, expected);
        }
    }

    [Fact]
    public async Task ActivityTokenCannotReplaceTransportChecksOrBrowserCredentials()
    {
        using var key = new LocalApiKey(McpScopes.ActivityRead, McpScopes.ActivityWrite);
        var insecure = key.RequestFor("GET");
        insecure.Request.Scheme = "http";
        await Rejected(insecure, 403);
        var wrongHost = key.RequestFor("POST");
        wrongHost.Request.Host = new HostString("planner.example.test");
        await Rejected(wrongHost, 403);
        var forwarded = key.RequestFor("GET");
        forwarded.Request.Headers["CF-Connecting-IP"] = "192.0.2.10";
        await Rejected(forwarded, 403);
        var origin = key.RequestFor("POST");
        origin.Request.Headers.Origin = "https://" + Host;
        await Rejected(origin, 401);
        var browser = key.RequestFor("GET");
        browser.Request.Headers.Cookie = $"{SessionCookies.Anti}={RandomToken()}";
        await Rejected(browser, 401);
        browser.Request.Headers.Authorization = "Bearer " + RandomToken();
        await Rejected(browser, 401);
        browser.Request.Headers.Remove("Authorization");
        await Invoke(browser);
        var unknown = key.RequestFor("GET");
        unknown.Request.Headers.Authorization = "Bearer " + RandomToken();
        await Rejected(unknown, 401);
        foreach (
            var path in new[] { "/api/activity/", "/api/planning/calendar", "/api/session", "/api/backups" }
        )
        {
            var another = key.RequestFor("GET");
            another.Request.Path = path;
            await Rejected(another, 401);
        }
    }

    private sealed class LocalApiKey : IDisposable
    {
        private readonly MemoryDocuments documents = new();
        private readonly string key;
        private readonly ServiceProvider services;

        public LocalApiKey(params string[] scopes)
        {
            var store = new McpKeyStore(documents);
            key = store.Issue(new McpAccessRequestDto(scopes, null), default);
            services = new ServiceCollection().AddSingleton(store).BuildServiceProvider();
        }

        public DefaultHttpContext RequestFor(string method)
        {
            var context = Request("/api/activity", method);
            context.RequestServices = services;
            context.Request.Headers.Authorization = "Bearer " + key;
            return context;
        }

        public void Revoke() =>
            documents.Delete(DayByDay.Security.Common.Domain.OwnerUser.OwnerId, "mcp-key");

        public void Dispose()
        {
            services.Dispose();
        }
    }

    private static DefaultHttpContext Navigation(string path)
    {
        var context = Request(path);
        context.Request.Headers["Sec-Fetch-Mode"] = "navigate";
        context.Request.Headers["Sec-Fetch-Dest"] = "document";
        context.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        return context;
    }

    private static DefaultHttpContext Request(string path, string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString(Host);
        context.Request.Method = method;
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = path;
        if (path != "/")
        {
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, null, "test"));
        }
        return context;
    }

    private async Task Rejected(HttpContext context, int status)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Invoke(context));
        Assert.Equal(status, error.Status);
    }

    private async Task Invoke(HttpContext context)
    {
        var middleware = new LocalAccessMiddleware(
            c => LocalAccessMiddleware.CheckBrowserWrite(c, _ => Task.CompletedTask),
            ingress
        );
        await LocalAccessMiddleware.SetSecurityHeaders(context, middleware.InvokeAsync);
        Assert.Equal("no-store", context.Response.Headers.CacheControl);
        Assert.Equal("no-referrer", context.Response.Headers["Referrer-Policy"]);
    }
}
