using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.OAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;
using HostProgram = DayByDay.Api.Host.Program;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// The real host over a disposable database: the product's pipeline, routes and request limits, and browsers that sign in
// through the fixture provider. Nothing leaves the machine.
internal sealed class BrowserHost : IAsyncDisposable
{
    private const string Local = "localhost:7443";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly GoogleFixture provider = new();
    private readonly HttpClient client = new(
        new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
        }
    );
    private IsolatedDatabase database = null!;
    private WebApplication app = null!;

    // The rows as they are stored.
    public NpgsqlDataSource Rows => database.Source;

    // One signed-in person.
    internal sealed record Browser(string Cookies, string Csrf);

    // With an ingress, a request to any other host than the local one arrives as if through the tunnel.
    public static async Task<BrowserHost> Start(
        PlanningDatabase source,
        McpIngress? ingress = null,
        Action<IServiceCollection>? configure = null
    )
    {
        var host = new BrowserHost { database = await source.Isolated() };
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                WebRootPath = host.root.CreateSubdirectory("wwwroot").FullName,
            }
        );
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.WebHost.ConfigureKestrel(HostProgram.ConfigureLimits);
        builder
            .Services.AddSingleton(host.database.Source)
            .AddSingleton(ingress ?? new McpIngress(null))
            .AddSingleton(new OAuthOptions { Issuer = "https://" + Local })
            .AddSingleton<IObjectStore>(new MemoryObjectStore())
            .AddFeatures()
            .AddWebServices()
            .AddSingleton<TimeProvider>(TimeProvider.System)
            .AddGoogle(host.provider);
        configure?.Invoke(builder.Services);
        host.app = builder.Build();
        host.app.Use(
            (context, next) =>
            {
                if (ingress == null || context.Request.Host.Value == Local)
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
        HostProgram.ConfigurePipeline(host.app);
        await host.app.StartAsync();
        host.client.BaseAddress = new Uri(host.app.Urls.Single());
        return host;
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        await database.DisposeAsync();
        root.Delete(true);
    }

    public async Task<HttpResponseMessage> Send(
        Browser? browser,
        string method,
        string path,
        object? body = null,
        string? etag = null
    )
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Host = Local;
        if (browser != null)
        {
            request.Headers.Add("Cookie", browser.Cookies);
            if (method != "GET")
            {
                request.Headers.Add("X-CSRF", browser.Csrf);
                request.Headers.Add("Origin", "https://" + Local);
            }
        }
        if (etag != null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }
        if (body != null)
        {
            request.Content = JsonContent.Create(body);
        }
        return await client.SendAsync(request);
    }

    // A request as it was built, for example one from a provider.
    public Task<HttpResponseMessage> Send(HttpRequestMessage request) => client.SendAsync(request);

    // Where the host listens, for a request that no HTTP client would write.
    public Uri Address => client.BaseAddress!;

    public IServiceProvider Services => app.Services;

    // The body of an answer that must have this status.
    public async Task<JsonElement> Json(
        Browser? browser,
        string method,
        string path,
        object? body = null,
        int expected = 200,
        string? etag = null
    )
    {
        using var response = await Send(browser, method, path, body, etag);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(
            (int)response.StatusCode == expected,
            $"{method} {path.Split('?')[0]} returned {(int)response.StatusCode}, expected {expected}: {text}"
        );
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static string Cookie(HttpResponseMessage response, string name) =>
        response
            .Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith(name + "=", StringComparison.Ordinal))
            .Split(';')[0];

    public async Task<Browser> SignIn(string name)
    {
        using var first = await Send(null, "GET", "/api/session");
        var status = (await first.Content.ReadFromJsonAsync<SessionDto>())!;
        var guest = new Browser(SessionCookies.Anti + "=" + status.Csrf, status.Csrf);
        provider.PersonEmail = name + "@example.test";
        provider.PersonSubject = "sub-" + name;
        using var begin = await Send(
            guest,
            "POST",
            "/api/session/login",
            new { provider = "google", returnTo = "/#/today" }
        );
        var state = provider.Record(
            (await begin.Content.ReadFromJsonAsync<string>())!,
            "https://" + Local,
            login: true
        );
        using var done = await Send(
            new(Cookie(begin, SessionCookies.Consent + state), ""),
            "GET",
            $"{SessionCookies.CallbackPath("google")}?state={state}&code={state}"
        );
        return new(Cookie(done, SessionCookies.Session) + "; " + guest.Cookies, status.Csrf);
    }
}
