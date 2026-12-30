using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Integrations;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Commands.SignInUser;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using HostProgram = DayByDay.Api.Host.Program;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class BrowserAccessTests : IAsyncLifetime
{
    private const string Local = "localhost:7443";
    private const string Public = "daybyday.example.test";
    private const string MachineHost = "mcp.example.test";
    private const string Session = "/api/session";
    private const string Private = "/api/unannotated";
    private const string Address = "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22";
    private const string Connect = "/api/integrations/google/connect";
    private static readonly string Callback = SessionCookies.CallbackPath("google");
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly GoogleFixture provider = new();
    private readonly Clock clock = new();
    private readonly MemoryVault vault = new();
    private readonly FakeDirectory directory = new();
    private readonly HttpClient client = new(
        new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
        }
    );
    private WebApplication app = null!;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset NowUtc { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => NowUtc;
    }

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                WebRootPath = root.CreateSubdirectory("wwwroot").FullName,
            }
        );
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        File.WriteAllText(Path.Combine(root.FullName, "wwwroot", "index.html"), "public shell");
        File.WriteAllText(Path.Combine(root.FullName, "wwwroot", "privacy.html"), "text of /privacy");
        File.WriteAllText(Path.Combine(root.FullName, "wwwroot", "terms.html"), "text of /terms");
        builder
            .Services.AddSingleton(new McpIngress(MachineHost, Public))
            .AddSingleton(
                new OAuthOptions { Issuer = $"https://{MachineHost}", AuthorizeBase = $"https://{Public}" }
            )
            .AddSingleton<IObjectStore>(new MemoryObjectStore())
            .AddFeatures()
            .AddWebServices()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IIntegrationVault>(vault)
            .AddSingleton<IUserDirectory>(directory)
            .AddSingleton<IRequestHandler<SignInUserCommand, Guid>>(directory)
            .AddGoogle(provider, clock);
        app = builder.Build();
        // Model the two Kestrel listeners on one ephemeral test socket.
        app.Use(
            (context, next) =>
            {
                if (context.Request.Host.Value == Local)
                {
                    context.Request.Scheme = "https";
                }
                else
                {
                    context.Connection.LocalPort = 8082;
                }
                return next(context);
            }
        );
        HostProgram.ConfigurePipeline(app);
        app.MapGet(Private, () => "private");
        await app.StartAsync();
        client.BaseAddress = new Uri(app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        root.Delete(true);
    }

    private async Task<HttpResponseMessage> Send(
        string host,
        string path,
        int expected = 200,
        string? cookie = null,
        string? csrf = null,
        object? body = null,
        string method = "GET",
        string? origin = null,
        string forwardedProto = "https"
    )
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Host = host;
        if (host != Local)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            request.Headers.Add("CF-Connecting-IP", "192.0.2.1");
        }
        if (cookie != null)
        {
            request.Headers.Add("Cookie", cookie);
        }
        if (csrf != null)
        {
            request.Headers.Add("X-CSRF", csrf);
            origin ??= "https://" + host;
        }
        if (origin != null)
        {
            request.Headers.Add("Origin", origin);
        }
        if (body != null)
        {
            request.Content = JsonContent.Create(body);
        }
        var response = await client.SendAsync(request);
        Assert.True(
            (int)response.StatusCode == expected,
            $"{method} {path.Split('?')[0]} returned {(int)response.StatusCode}, expected {expected}."
        );
        if (expected is 401 or 403)
        {
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("errorCode", await response.Content.ReadAsStringAsync());
        }
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("no-store", response.Headers.GetValues("Cloudflare-CDN-Cache-Control").Single());
        return response;
    }

    [Theory]
    [InlineData(Local)]
    [InlineData(Public)]
    public async Task NotificationWorkerIsAStaticBrowserAssetAndTheInboxStaysPrivate(string host)
    {
        const string worker = "/notification-worker.js";
        var folder = Path.Combine(root.FullName, "wwwroot");
        File.WriteAllText(Path.Combine(folder, "notification-worker.js"), "// test worker");
        File.WriteAllText(Path.Combine(folder, "unlisted.js"), "// private");
        using var script = await Send(host, worker);
        Assert.Equal("text/javascript", script.Content.Headers.ContentType?.MediaType);
        Assert.Equal("// test worker", await script.Content.ReadAsStringAsync());
        await Send(host, "/unlisted.js", 401);
        await Send(host, "/api/messages/notifications", 401);
        await Send(MachineHost, worker, 403);
    }

    [Fact]
    public async Task OnlyTheBrowserEntryRedirectsFromHttpToTheConfiguredHttpsOrigin()
    {
        foreach (var method in new[] { "GET", "HEAD" })
        {
            using var redirect = await Send(
                Public,
                "/?next=https://other.example.com",
                301,
                method: method,
                forwardedProto: "http"
            );
            Assert.Equal($"https://{Public}/", redirect.Headers.Location?.AbsoluteUri);
            Assert.False(redirect.Headers.Contains("Set-Cookie"));
            Assert.Empty(await redirect.Content.ReadAsByteArrayAsync());
        }
        await Send(MachineHost, "/", 403, forwardedProto: "http");
        await Send("other.example.test", "/", 403, forwardedProto: "http");
        await Send(Public, "/", 403, forwardedProto: "http,https");
        await Send(Public, Session, 403, forwardedProto: "http");
        await Send(Public, Callback + "?code=fixture", 403, forwardedProto: "http");
        foreach (var path in new[] { "/", "/api/mcp", "/api/mail/push" })
        {
            await Send(MachineHost, path, 403, method: "POST", forwardedProto: "http");
            await Send(Public, path, 403, method: "POST", forwardedProto: "http");
        }
    }

    private static string Cookie(HttpResponseMessage response, string name, int age)
    {
        var cookie = response
            .Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith(name + "=", StringComparison.Ordinal));
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        foreach (var attribute in new[] { "path=/", "secure", "httponly", "samesite=lax", $"max-age={age}" })
        {
            Assert.Contains(attribute, cookie, StringComparison.OrdinalIgnoreCase);
        }
        return cookie.Split(';')[0];
    }

    private async Task<SessionDto> Status(string host, string? cookie = null)
    {
        using var response = await Send(host, Session, cookie: cookie);
        var status = (await response.Content.ReadFromJsonAsync<SessionDto>())!;
        if (cookie == null)
        {
            Assert.False(status.Authenticated);
            Assert.Null(status.Email);
            Assert.Null(status.Role);
            Assert.Null(status.ExpiresUtc);
            Assert.Contains(response.Headers.GetValues("Set-Cookie"), s =>
                s.StartsWith(SessionCookies.Anti + "=" + status.Csrf, StringComparison.Ordinal)
                && s.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase)
            );
        }
        return status;
    }

    private async Task<bool> Connected(string host, string cookie)
    {
        using var response = await Send(host, "/api/integrations", cookie: cookie);
        return Assert.Single((await response.Content.ReadFromJsonAsync<IntegrationDto[]>())!).Connected;
    }

    // Every person signs in through the same route, with a provider the host offers.
    private async Task<(string Path, string Cookie)> Begin(string host, string? returnTo = null)
    {
        var status = await Status(host);
        Assert.Equal(("google", "Google"), (Assert.Single(status.Providers).Id, status.Providers[0].Name));
        using var response = await Send(
            host,
            Session + "/login",
            200,
            SessionCookies.Anti + "=" + status.Csrf,
            status.Csrf,
            new { provider = "google", returnTo },
            "POST"
        );
        var state = provider.Record(
            (await response.Content.ReadFromJsonAsync<string>())!,
            "https://" + host,
            login: true
        );
        return (
            $"{Callback}?state={state}&code={state}",
            Cookie(response, SessionCookies.Consent + state, 300)
        );
    }

    // The gate sits after authentication, so a session's own requests are held by that user's restore and nobody
    // else's. A request without a session is never held, and the cookie of one browser never borrows another's lease.
    [Fact]
    public async Task ARestoreRefusesTheSignedInUsersRequestsInTheRealPipelineAndNobodyElses()
    {
        var start = await Begin(Local);
        using var completed = await Send(Local, start.Path, 302, start.Cookie);
        var mine = Cookie(completed, SessionCookies.Session, 2592000);
        await Send(Local, Private, cookie: mine);
        var me = await directory.Handle(new("google", GoogleFixture.Subject, GoogleFixture.Email), default);

        var gate = app.Services.GetRequiredService<BackupGate>();
        // Another user's restore leaves this one's request alone.
        using (await gate.BeginRestore(Guid.NewGuid(), default))
        {
            await Send(Local, Private, cookie: mine);
        }
        using (await gate.BeginRestore(me, default))
        {
            using var busy = await Send(Local, Private, 503, mine);
            Assert.Contains("backup_busy", await busy.Content.ReadAsStringAsync());
            // No session means no lease, so sign-in and the public shell carry on and an anonymous request is still refused
            // for its missing session rather than for the restore.
            await Send(Local, Private, 401);
            await Send(Local, Session);
            await Send(Local, "/");
        }
        await Send(Local, Private, cookie: mine);
    }

    [Theory]
    [InlineData(Local, Public)]
    [InlineData(Public, Local)]
    public async Task SignInIsBoundToItsHostAndBrowserAndStoresNoGrant(string first, string second)
    {
        using var shell = await Send(first, "/");
        Assert.Equal("public shell", await shell.Content.ReadAsStringAsync());
        var start = await Begin(first);
        var competing = await Begin(second);
        // An attempt belongs to the host and the browser that began it.
        using var wrong = await Send(second, start.Path, 302, start.Cookie);
        Assert.Equal("/?signin=failed", wrong.Headers.Location?.OriginalString);
        using var completed = await Send(first, start.Path, 302, start.Cookie);
        Assert.Equal("/#/today", completed.Headers.Location?.OriginalString);
        var mine = Cookie(completed, SessionCookies.Session, 2592000);
        // A used attempt never works twice, and another host never completes it.
        foreach (var (host, attempt) in new[] { (first, start), (first, competing) })
        {
            using var failed = await Send(host, attempt.Path, 302, attempt.Cookie);
            Assert.Equal("/?signin=failed", failed.Headers.Location?.OriginalString);
            Assert.DoesNotContain(failed.Headers.GetValues("Set-Cookie"), c =>
                c.StartsWith(SessionCookies.Session, StringComparison.Ordinal)
            );
        }
        // Signing in connects nothing. That is a separate choice in Settings.
        var active = await Status(first, mine);
        Assert.True(active.Authenticated);
        Assert.Equal((GoogleFixture.Email, UserRoles.User), (active.Email, active.Role));
        Assert.False(await Connected(first, mine));
        Assert.Equal(
            clock.NowUtc.AddDays(30).ToUnixTimeSeconds(),
            active.ExpiresUtc!.Value.ToUnixTimeSeconds()
        );
        await Send(first, Private, cookie: mine);
        await Send(first, "/api/openapi/v1.json", cookie: mine);
        await Send(second, Private, 401, mine);
        var next = await Begin(second, "/#/questions");
        using var login = await Send(second, next.Path, 302, next.Cookie);
        Assert.Equal("/#/questions", login.Headers.Location?.OriginalString);
        var other = Cookie(login, SessionCookies.Session, 2592000);
        var cookies = mine + "; " + SessionCookies.Anti + "=" + active.Csrf;
        await Send(first, Session + "/logout", 403, cookies, method: "POST");
        await Send(
            first,
            Session + "/logout",
            403,
            cookies,
            active.Csrf,
            method: "POST",
            origin: "https://" + second
        );
        using var consent = await Send(first, Connect, 200, cookies, active.Csrf, method: "POST");
        var consentState = provider.Record(
            (await consent.Content.ReadFromJsonAsync<string>())!,
            "https://" + first
        );
        var binding = Cookie(consent, SessionCookies.Consent + consentState, 300);
        using var logout = await Send(first, Session + "/logout", 200, cookies, active.Csrf, method: "POST");
        Assert.Contains(logout.Headers.GetValues("Set-Cookie"), c =>
            c.StartsWith(SessionCookies.Session + "=;", StringComparison.Ordinal)
        );
        using var revoked = await Send(
            first,
            Callback + $"?state={consentState}&code={consentState}",
            302,
            mine + "; " + binding
        );
        Assert.Equal("/?signin=failed", revoked.Headers.Location?.OriginalString);
        await Send(first, Private, 401, mine);
        var remaining = await Status(second, other);
        Assert.True(remaining.Authenticated);
        // The session that is left connects the account, sees it and disconnects it.
        var others = other + "; " + SessionCookies.Anti + "=" + remaining.Csrf;
        using var again = await Send(second, Connect, 200, others, remaining.Csrf, method: "POST");
        var state = provider.Record((await again.Content.ReadFromJsonAsync<string>())!, "https://" + second);
        using var connected = await Send(
            second,
            Callback + $"?state={state}&code={state}",
            302,
            other + "; " + Cookie(again, SessionCookies.Consent + state, 300)
        );
        Assert.Equal("/?integration=connected", connected.Headers.Location?.OriginalString);
        Assert.True(await Connected(second, other));
        await Send(second, "/api/integrations/google", 200, others, remaining.Csrf, method: "DELETE");
        Assert.False(await Connected(second, other));
        clock.NowUtc = clock.NowUtc.AddDays(30);
        await Send(second, Private, 401, other);
        await Send(second, Session + "/logout", 401, other, method: "POST");
        Assert.False((await Status(second, other)).Authenticated);
    }

    [Theory]
    [InlineData("/privacy")]
    [InlineData("/terms")]
    public async Task APublicPageOpensOnTheBrowserHostsOnly(string path)
    {
        foreach (var host in new[] { Local, Public })
        {
            using var page = await Send(host, path);
            Assert.Equal("text of " + path, await page.Content.ReadAsStringAsync());
            Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
            await Send(host, path + "/", 401);
            await Send(host, path, 401, method: "POST");
        }
        await Send(MachineHost, path, 403);
    }

    [Fact]
    public async Task EveryPrivateOperationRequiresAuthenticationBeforeDispatch()
    {
        var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(ArchitectureTests.Root, "docs/backend/openapi.json"))
        );
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                if (
                    path.Name
                    is Session
                        or "/api/session/{provider}/callback"
                        or "/api/session/login"
                        or "/api/mail/push"
                        or "/api/planning/sync/notify"
                        or "/api/sms/inbound"
                        or "/api/sms/status/{reference}"
                        // OAuth clients have no session. The user approves in the web app instead.
                        or "/api/oauth/authorize"
                        or "/api/oauth/register"
                        or "/api/oauth/token"
                        or "/api/oauth/revoke"
                        or "/.well-known/oauth-protected-resource/{user}"
                        or "/.well-known/oauth-authorization-server"
                )
                {
                    continue;
                }
                Assert.True(method.Value.GetProperty("security")[0].TryGetProperty("Session", out _));
                var url = path.Name.Replace("{id}", Guid.NewGuid().ToString("D"), StringComparison.Ordinal);
                foreach (var host in new[] { Local, Public })
                {
                    await Send(host, url, 401, method: method.Name.ToUpperInvariant());
                }
            }
        }
        await Send(Local, Private, 401);
        await Send(Public, Private, 401);
        await Send(Public, "/api/openapi/v1.json", 401);
        await Send(Public, Callback + "/", 403);
        await Send(Public, "/api/session/google/Callback", 403);
        await Send(Public, Session + "/login", 403, method: "POST");
        await Send(MachineHost, Session, 403);
        await Send(Public, "/api/mail/push", 403, method: "POST");
        await Send(Public, "/api/planning/sync/notify", 403, method: "POST");
        await Send(Public, "/api/sms/inbound", 403, method: "POST");
        await Send(Public, "/api/sms/status/" + new string('0', 32), 403, method: "POST");
        await Send(Local, "/api/planning/sync/notify", 401, method: "POST");
        await Send(Public, "/", 401, method: "POST");
        await Send("other.example.test", "/", 403);
    }

    // The 429 contract for automated clients: a Retry-After header and a body that repeats it with the quota.
    private static async Task AssertRateLimit(HttpResponseMessage response, int limit)
    {
        var header = Assert.Single(response.Headers.GetValues("Retry-After"));
        var seconds = int.Parse(header, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(seconds, 1, 60);
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("RATE_LIMITED", body.GetProperty("code").GetString());
        Assert.Equal(seconds, body.GetProperty("retryAfterSeconds").GetInt32());
        Assert.Equal(limit, body.GetProperty("limit").GetInt32());
        Assert.Equal("1 minute", body.GetProperty("window").GetString());
        // Existing clients keep reading the original fields.
        Assert.Equal("rate_limit", body.GetProperty("errorCode").GetString());
        Assert.Equal("rate_limit", body.GetProperty("messageError").GetString());
        Assert.True(body.GetProperty("data").TryGetProperty("correlation", out _));
    }

    [Fact]
    public async Task TheMcpQuotaIs60RequestsAPerMinuteAndAnswers429WithRetryAfter()
    {
        for (var i = 0; i < 60; ++i)
        {
            await Send(Local, Address, 401, method: "POST");
        }
        using var limited = await Send(Local, Address, 429, method: "POST");
        await AssertRateLimit(limited, 60);
        // The quota belongs to that user's address.
        await Send(Local, "/" + Guid.NewGuid().ToString("D"), 401, method: "POST");
    }

    [Fact]
    public async Task ExhaustingEntryBudgetLeavesMachineChallengesAndLocalAccessAvailable()
    {
        for (var i = 0; i < 30; ++i)
        {
            await Send(Public, Session + "/login", 403, method: "POST");
        }
        using var limited = await Send(Public, Session + "/login", 429, method: "POST");
        await AssertRateLimit(limited, 30);
        await Send(Public, Session + "/login/", 429, method: "POST");
        await Send(Local, Session);
        // An OAuth client learns from the challenge of a user's address where that address's metadata is. The bare
        // hostname is nobody's address.
        await Send(MachineHost, "/", 403, method: "POST");
        using var addressed = await Send(MachineHost, Address, 401, method: "POST");
        Assert.Equal(
            $"Bearer realm=\"DayByDay\", resource_metadata=\"https://{MachineHost}/.well-known/oauth-protected-resource{Address}\"",
            addressed.Headers.WwwAuthenticate.Single().ToString()
        );
        await Send(MachineHost, Address.ToUpperInvariant(), 403, method: "POST");
        await Send(MachineHost, Address + "/", 403, method: "POST");
        await Send(Public, Address, 403, method: "POST");
        await Send(MachineHost, "/api/mail/push", 400, body: new { }, method: "POST");
    }
}
