using System.Security.Cryptography;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Models.Security.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class SessionMiddlewareTests
{
    private const string Host = "localhost:7443";
    private readonly McpIngress ingress = new(null);

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public async Task OnlyTopLevelRedirectHomeAndPublicPagesTolerateCrossSiteNavigation()
    {
        var callback = Navigation(SessionCookies.CallbackPath("google"));
        await Invoke(callback);
        await Invoke(Navigation("/"));
        await Invoke(Navigation("/privacy"));
        await Invoke(Navigation("/terms"));
        await Rejected(Navigation("/terms/other"), 403);
        await Rejected(Navigation("/api/session"), 403);
        callback.Request.Headers["Sec-Fetch-Dest"] = "iframe";
        await Rejected(callback, 403);
        await Invoke(Request("/api/activity"));
        await Invoke(Request("/api/openapi/v1.json"));
        await Invoke(Request("/api/planning/tasks"));
        await Invoke(Request("/api/planning/calendar"));
        await Invoke(Request("/api/session"));
    }

    [Theory]
    [InlineData("/api/session/login", "POST")]
    [InlineData("/api/session/logout", "POST")]
    [InlineData("/api/integrations/google/connect", "POST")]
    [InlineData("/api/integrations/google", "DELETE")]
    [InlineData("/api/users/11111111-1111-1111-1111-111111111111/role", "PUT")]
    [InlineData("/api/planning/calendar", "POST")]
    [InlineData("/api/activity", "POST")]
    [InlineData("/api/backups", "POST")]
    [InlineData("/api/backups/upload", "POST")]
    [InlineData("/api/backups/11111111-1111-1111-1111-111111111111/restore", "POST")]
    [InlineData("/api/encryption/key", "POST")]
    [InlineData("/api/questions", "POST")]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "PUT")]
    [InlineData("/api/questions/11111111-1111-1111-1111-111111111111", "DELETE")]
    [InlineData("/api/questions/tags/11111111-1111-1111-1111-111111111111", "PUT")]
    [InlineData("/api/questions/tags/11111111-1111-1111-1111-111111111111", "DELETE")]
    [InlineData("/api/messages", "POST")]
    [InlineData("/api/mail/settings", "PUT")]
    [InlineData("/api/mail/notifications/read", "PUT")]
    [InlineData("/api/mail/watch", "POST")]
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
    [InlineData("/api/messages")]
    [InlineData("/api/openai")]
    [InlineData("/api/sms")]
    [InlineData("/api/sms/threads")]
    [InlineData("/api/admin/sms")]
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
        DefaultHttpContext Push(string target = EmailPush.Path, string method = "POST")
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
                Push(EmailPush.Path + "?debug=1"),
                Push(EmailPush.Path + "/"),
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
        var local = Request(EmailPush.Path, "POST");
        local.Request.Headers.Authorization = "Bearer synthetic.oidc.token";
        await Rejected(local, 401);
        var browser = Request(EmailPush.Path, "POST");
        browser.Request.Headers.Origin = "https://" + Host;
        var anti = RandomToken();
        browser.Request.Headers.Cookie = $"{SessionCookies.Anti}={anti}";
        browser.Request.Headers["X-CSRF"] = anti;
        await Rejected(browser, 401);
        Assert.Equal(1, reached);
    }

    [Theory]
    [InlineData(SmsWebhook.InboundPath)]
    [InlineData(SmsWebhook.StatusPrefix + "0123456789abcdef0123456789abcdef")]
    public async Task TextMessageReportsAreReachableOnlyThroughTheConnectorWithTheirExactTarget(string path)
    {
        var reached = 0;
        var middleware = new LocalAccessMiddleware(
            _ =>
            {
                reached++;
                return Task.CompletedTask;
            },
            new McpIngress("planner.example.test", "browser.example.test")
        );
        DefaultHttpContext Report(string? target = null, string method = "POST", string? routed = null)
        {
            target ??= path;
            var context = Request(routed ?? target.Split('?')[0], method);
            context.Request.QueryString = target.Contains('?')
                ? new QueryString(target[target.IndexOf('?')..])
                : default;
            context.Features.Get<IHttpRequestFeature>()!.RawTarget = target;
            context.Request.Host = new HostString("planner.example.test");
            context.Request.Headers["CF-Connecting-IP"] = "192.0.2.1";
            context.Request.Headers["X-Forwarded-Proto"] = "https";
            context.Request.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
            context.Connection.LocalPort = 8081;
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
            return context;
        }
        DefaultHttpContext With(Action<HttpRequest> change)
        {
            var context = Report();
            change(context.Request);
            return context;
        }

        await middleware.InvokeAsync(Report());
        Assert.Equal(1, reached);
        foreach (
            var rejected in new[]
            {
                Report(path + "?debug=1"),
                Report(path + "/"),
                Report(path + "0"),
                Report(path[..^1]),
                Report(path.ToUpperInvariant()),
                Report(path.Replace("/sms/", "/SMS/")),
                Report(path.Replace("/sms/", "/%73ms/"), routed: path),
                Report("//" + path[1..], routed: path),
                Report("https://planner.example.test" + path, routed: path),
                Report(method: "GET"),
                Report(method: "PUT"),
                With(request => request.Headers.Cookie = "session=1"),
                With(request => request.Headers.Origin = "https://other.example.test"),
                With(request => request.Headers["Sec-Fetch-Site"] = "cross-site"),
                With(request => request.Headers.Remove("CF-Connecting-IP")),
                With(request => request.Headers["X-Forwarded-Proto"] = "http"),
                // The hostname of the browser never serves them.
                With(request => request.Host = new HostString("browser.example.test")),
            }
        )
        {
            Assert.Equal(
                403,
                (await Assert.ThrowsAsync<ApiErrorException>(() => middleware.InvokeAsync(rejected))).Status
            );
        }
        // A provider signs its request and sends a plain form, nothing else.
        foreach (
            var rejected in new[]
            {
                With(request => request.Headers.Authorization = "Bearer synthetic"),
                With(request => request.ContentType = "application/json"),
                With(request => request.ContentType = "multipart/form-data; boundary=x"),
                With(request => request.ContentType = null),
                With(request => request.Headers.ContentEncoding = "gzip"),
            }
        )
        {
            Assert.Equal(
                401,
                (await Assert.ThrowsAsync<ApiErrorException>(() => middleware.InvokeAsync(rejected))).Status
            );
        }

        // The local listener never serves them, even with browser CSRF, and neither one of their variants.
        foreach (var target in new[] { path, path + "/", path.ToUpperInvariant() })
        {
            var browser = Request(target, "POST");
            browser.Request.Headers.Origin = "https://" + Host;
            var anti = RandomToken();
            browser.Request.Headers.Cookie = $"{SessionCookies.Anti}={anti}";
            browser.Request.Headers["X-CSRF"] = anti;
            await Rejected(browser, 401);
        }
        Assert.Equal(1, reached);
    }

    // The browser signs in with a cookie and an assistant uses its own user's MCP address. A bearer opens nothing else.
    [Theory]
    [InlineData("/api/activity", "GET")]
    [InlineData("/api/activity", "POST")]
    [InlineData("/api/questions", "GET")]
    [InlineData("/api/questions/tags", "GET")]
    [InlineData("/api/planning/tasks", "POST")]
    [InlineData("/api/messages", "POST")]
    [InlineData("/api/session", "GET")]
    [InlineData("/api/users", "GET")]
    [InlineData("/api/encryption", "GET")]
    [InlineData("/api/encryption/key", "POST")]
    [InlineData("/api/mcp", "POST")]
    public async Task ABearerTokenOpensNoRouteOfTheBrowser(string path, string method)
    {
        var context = Request(path, method);
        context.Request.Headers.Authorization = "Bearer " + RandomToken();
        await Rejected(context, 401);
        context.Request.Scheme = "http";
        await Rejected(context, 403);
    }

    [Theory]
    [InlineData("/api/session/google/callback", 200)]
    [InlineData("/api/session/other/callback", 200)]
    [InlineData("/api/session/Google/callback", 403)]
    [InlineData("/api/session/google/callback/", 403)]
    [InlineData("/api/session/a-provider-with-a-long-name/callback", 403)]
    [InlineData("/api/session//callback", 403)]
    public async Task OnlyAProvidersExactCallbackMayBeOpenedFromAnotherSite(string path, int status)
    {
        if (status == 200)
        {
            await Invoke(Navigation(path));
        }
        else
        {
            await Rejected(Navigation(path), status);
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
