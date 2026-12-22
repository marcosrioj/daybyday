using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using HostProgram = DayByDay.Api.Host.Program;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// The OAuth routes through the real pipeline: the machine hostname, the browser hostname and the local address.
[Collection("planning")]
public sealed class OAuthHostTests(PlanningDatabase database) : IAsyncLifetime
{
    private const string Local = "localhost:7443";
    private const string Public = "daybyday.example.test";
    private const string MachineHost = "mcp.example.test";
    private const string Redirect = "https://client.example.test/callback";
    private const string Verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ0123456789";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly HttpClient client = new(
        new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
        }
    );
    private McpKeyStore keys = null!;
    private WebApplication app = null!;

    public async Task InitializeAsync()
    {
        if (database.Source == null)
        {
            return;
        }
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                WebRootPath = root.CreateSubdirectory("wwwroot").FullName,
            }
        );
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        keys = new McpKeyStore(root.FullName);
        builder
            .Services.AddSingleton(new Machine(root.FullName))
            .AddSingleton(database.Source)
            .AddSingleton(new McpIngress(MachineHost, Public))
            .AddSingleton(
                new OAuthOptions { Issuer = $"https://{MachineHost}", AuthorizeBase = $"https://{Public}" }
            )
            .AddSingleton<IObjectStore>(new MemoryObjectStore())
            .AddFeatures()
            .AddWebServices()
            .AddSingleton(keys);
        app = builder.Build();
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
        await app.StartAsync();
        client.BaseAddress = new Uri(app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        if (app != null)
        {
            await app.DisposeAsync();
        }
        root.Delete(true);
    }

    private async Task<HttpResponseMessage> Send(
        string host,
        string path,
        HttpMethod? method = null,
        HttpContent? content = null,
        string? bearer = null,
        bool connector = true,
        string? cookie = null,
        string address = "192.0.2.1"
    )
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path) { Content = content };
        request.Headers.Host = host;
        if (host != Local)
        {
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("CF-Connecting-IP", address);
        }
        if (bearer != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }
        if (cookie != null)
        {
            request.Headers.Add("Cookie", cookie);
        }
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        return await client.SendAsync(request);
    }

    private static FormUrlEncodedContent Form(params (string, string)[] fields) =>
        new(fields.Select(field => new KeyValuePair<string, string>(field.Item1, field.Item2)));

    private async Task<string> Register(string host = MachineHost)
    {
        using var response = await Send(
            host,
            "/api/oauth/register",
            HttpMethod.Post,
            JsonContent.Create(new { client_name = "Host test", redirect_uris = new[] { Redirect } })
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("client_id").GetString()!;
    }

    private static string Challenge() =>
        Convert
            .ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    [PlanningFact]
    public async Task MetadataIsPublicOnTheMachineHostnameAndNowhereElseThroughTheConnector()
    {
        using var resource = await Send(MachineHost, "/.well-known/oauth-protected-resource");
        Assert.Equal(HttpStatusCode.OK, resource.StatusCode);
        Assert.Equal("application/json", resource.Content.Headers.ContentType?.MediaType);
        var document = await resource.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"https://{MachineHost}", document.GetProperty("resource").GetString());

        using var server = await Send(MachineHost, "/.well-known/oauth-authorization-server");
        var meta = await server.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            $"https://{Public}/api/oauth/authorize",
            meta.GetProperty("authorization_endpoint").GetString()
        );
        Assert.Equal(
            $"https://{MachineHost}/api/oauth/token",
            meta.GetProperty("token_endpoint").GetString()
        );

        using var local = await Send(Local, "/.well-known/oauth-authorization-server");
        Assert.Equal(HttpStatusCode.OK, local.StatusCode);
        // A cookie or a key on these routes is refused. They never use either.
        using var withCookie = await Send(
            MachineHost,
            "/.well-known/oauth-authorization-server",
            cookie: "a=b"
        );
        Assert.Equal(HttpStatusCode.Forbidden, withCookie.StatusCode);
        using var withKey = await Send(
            MachineHost,
            "/.well-known/oauth-authorization-server",
            bearer: new string('a', 64)
        );
        Assert.Equal(HttpStatusCode.Unauthorized, withKey.StatusCode);
        // The machine hostname serves nothing else.
        using var other = await Send(MachineHost, "/api/oauth/connections");
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        using var wrongMethod = await Send(MachineHost, "/api/oauth/token");
        Assert.Equal(HttpStatusCode.Forbidden, wrongMethod.StatusCode);
    }

    [PlanningFact]
    public async Task RegistrationAndErrorsFollowTheStandardShape()
    {
        using var bad = await Send(
            MachineHost,
            "/api/oauth/register",
            HttpMethod.Post,
            JsonContent.Create(
                new { client_name = "x", redirect_uris = new[] { "http://client.example.test/cb" } }
            )
        );
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var error = await bad.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("invalid_redirect_uri", error.GetProperty("error").GetString());
        Assert.True(error.TryGetProperty("error_description", out _));

        using var token = await Send(
            MachineHost,
            "/api/oauth/token",
            HttpMethod.Post,
            Form(("grant_type", "authorization_code"), ("client_id", "nobody"))
        );
        Assert.Equal(HttpStatusCode.Unauthorized, token.StatusCode);
        Assert.Equal(
            "invalid_client",
            (await token.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()
        );

        // A token request is a form. JSON is refused before any code runs.
        using var json = await Send(
            MachineHost,
            "/api/oauth/token",
            HttpMethod.Post,
            JsonContent.Create(new { })
        );
        Assert.True(json.StatusCode is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.Unauthorized);

        using var revoke = await Send(
            MachineHost,
            "/api/oauth/revoke",
            HttpMethod.Post,
            Form(("token", "unknown"))
        );
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
    }

    // A token request that fails for any reason except the rate limit: the client is unknown.
    private async Task<HttpResponseMessage> Token(string clientId, string address) =>
        await Send(
            MachineHost,
            "/api/oauth/token",
            HttpMethod.Post,
            Form(("grant_type", "authorization_code"), ("client_id", clientId)),
            address: address
        );

    [PlanningFact]
    public async Task ANoisyClientIsLimitedAndDoesNotBlockAnotherClientOrAddress()
    {
        for (var call = 0; call < OAuthRateLimits.PerClient; call++)
        {
            using var response = await Token("noisy-client", "198.51.100.10");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        using var refused = await Token("noisy-client", "198.51.100.10");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.NotNull(refused.Headers.RetryAfter);
        var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(OAuthRateLimits.PerClient, body.GetProperty("limit").GetInt32());

        // Another client from another address is untouched, and so is another client on the noisy address.
        using var elsewhere = await Token("quiet-client", "198.51.100.11");
        Assert.Equal(HttpStatusCode.Unauthorized, elsewhere.StatusCode);
        using var sameAddress = await Token("quiet-client", "198.51.100.10");
        Assert.Equal(HttpStatusCode.Unauthorized, sameAddress.StatusCode);
        // The noisy client stays refused, wherever it calls from.
        using var moved = await Token("noisy-client", "198.51.100.12");
        Assert.Equal(HttpStatusCode.TooManyRequests, moved.StatusCode);
    }

    [PlanningFact]
    public async Task OneAddressIsLimitedWhicheverClientsItUses()
    {
        for (var call = 0; call < OAuthRateLimits.PerAddress; call++)
        {
            using var response = await Token($"client-{call}", "198.51.100.20");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        using var refused = await Token("client-fresh", "198.51.100.20");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(
            OAuthRateLimits.PerAddress,
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("limit").GetInt32()
        );
        // The metadata documents count against the address too, and another address is free.
        using var metadata = await Send(
            MachineHost,
            "/.well-known/oauth-authorization-server",
            address: "198.51.100.20"
        );
        Assert.Equal(HttpStatusCode.TooManyRequests, metadata.StatusCode);
        using var other = await Token("client-fresh", "198.51.100.21");
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [PlanningFact]
    public async Task TheGeneralCeilingStillHoldsForEveryCallerTogether()
    {
        for (var call = 0; call < OAuthRateLimits.Ceiling; call++)
        {
            using var response = await Send(
                MachineHost,
                "/.well-known/oauth-authorization-server",
                address: $"203.0.113.{call % 250 + 1}"
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        using var refused = await Send(
            MachineHost,
            "/.well-known/oauth-authorization-server",
            address: "198.51.100.30"
        );
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(
            OAuthRateLimits.Ceiling,
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("limit").GetInt32()
        );
    }

    [PlanningFact]
    public async Task RoutesThatAreNotPublicOAuthKeepTheirOwnQuotaAndSpendNothingOfTheOAuthLimits()
    {
        for (var call = 0; call < OAuthRateLimits.PerAddress + 5; call++)
        {
            using var response = await Send(Local, "/api/session");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
        using var oauth = await Token("quiet-client", "198.51.100.40");
        Assert.Equal(HttpStatusCode.Unauthorized, oauth.StatusCode);
    }

    [PlanningFact]
    public async Task AuthorizeSendsTheBrowserToTheOwnerApprovalPage()
    {
        var id = await Register();
        var query = QueryHelpers.AddQueryString(
            "/api/oauth/authorize",
            new Dictionary<string, string?>
            {
                ["client_id"] = id,
                ["redirect_uri"] = Redirect,
                ["response_type"] = "code",
                ["scope"] = "planning:read",
                ["state"] = "abc",
                ["code_challenge"] = Challenge(),
                ["code_challenge_method"] = "S256",
            }
        );
        using var response = await Send(Public, query);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith($"https://{Public}/#/settings/mcp/connect/", response.Headers.Location!.ToString());

        // A redirect address that was never registered is an error page, not a redirect.
        using var evil = await Send(
            Public,
            query
                .Replace("client.example.test", "evil.example.test")
                .Replace("%3A%2F%2Fclient", "%3A%2F%2Fevil")
        );
        Assert.Equal(HttpStatusCode.BadRequest, evil.StatusCode);
        Assert.Null(evil.Headers.Location);

        // The approval page itself needs the owner.
        var pending = response.Headers.Location!.ToString();
        using var anonymous = await Send(
            Public,
            "/api/oauth/requests/" + pending[(pending.LastIndexOf('/') + 1)..]
        );
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var connections = await Send(Public, "/api/oauth/connections");
        Assert.Equal(HttpStatusCode.Unauthorized, connections.StatusCode);
    }

    private async Task<string> AccessToken(params string[] scopes)
    {
        var id = await Register();
        // The owner's approval needs a signed-in browser. The tests stand in for it with the service.
        using var scope = app.Services.CreateScope();
        var service =
            scope.ServiceProvider.GetRequiredService<DayByDay.Security.Business.Session.OAuth.Abstractions.IOAuthService>();
        var location = await service.Authorize(
            new(id, Redirect, "code", string.Join(' ', scopes), "s", Challenge(), "S256", null),
            default
        );
        var redirect = await service.Decide(
            location[(location.LastIndexOf('/') + 1)..],
            new(true, scopes),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(redirect).Query)["code"].ToString();
        using var response = await Send(
            MachineHost,
            "/api/oauth/token",
            HttpMethod.Post,
            Form(
                ("grant_type", "authorization_code"),
                ("code", code),
                ("redirect_uri", Redirect),
                ("client_id", id),
                ("code_verifier", Verifier),
                ("resource", $"https://{MachineHost}")
            )
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("access_token")
            .GetString()!;
    }

    private static StringContent Rpc(string method, object? parameters = null) =>
        new(
            JsonSerializer.Serialize(
                new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method,
                    @params = parameters ?? new { },
                }
            ),
            Encoding.UTF8,
            "application/json"
        );

    [PlanningFact]
    public async Task AnAccessTokenOpensTheMcpRouteWithinItsScopesAndAChallengeNamesTheMetadata()
    {
        var token = await AccessToken(McpScopes.PlanningRead);

        using var list = await Send(MachineHost, "/", HttpMethod.Post, Rpc("tools/list"), token);
        Assert.NotEqual(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, list.StatusCode);

        // A tool outside the granted scopes is refused with the standard challenge.
        using var write = await Send(
            MachineHost,
            "/",
            HttpMethod.Post,
            Rpc(
                "tools/call",
                new
                {
                    name = "task_create",
                    arguments = new { task = new { title = "x" }, detail = "Test detail." },
                }
            ),
            token
        );
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.StartsWith(
            "Bearer error=\"insufficient_scope\", resource_metadata=",
            write.Headers.WwwAuthenticate.Single().ToString()
        );

        using var bad = await Send(MachineHost, "/", HttpMethod.Post, Rpc("tools/list"), new string('0', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Contains("error=\"invalid_token\"", bad.Headers.WwwAuthenticate.Single().ToString());
        using var none = await Send(MachineHost, "/", HttpMethod.Post, Rpc("tools/list"));
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.DoesNotContain("error=", none.Headers.WwwAuthenticate.Single().ToString());
    }

    [PlanningFact]
    public async Task AnOAuthTokenDoesNotOpenTheLocalScriptRoutes()
    {
        var token = await AccessToken(McpScopes.KnowledgeRead, McpScopes.ActivityRead);
        // Local scripts keep the static key. A token for the MCP route is not one.
        using var questions = await Send(Local, "/api/questions", bearer: token);
        Assert.Equal(HttpStatusCode.Unauthorized, questions.StatusCode);
    }

    [PlanningFact]
    public async Task TheStaticKeyKeepsWorkingAndCanBeSwitchedOff()
    {
        var key = keys.Issue(new([McpScopes.PlanningRead], keys.Status(null).KeyId), default);
        using var accepted = await Send(MachineHost, "/", HttpMethod.Post, Rpc("tools/list"), key);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        var off = new McpKeyStore(root.FullName, enabled: false);
        Assert.Null(off.TryAuthenticate(key));
        Assert.False(off.Status(null).StaticKeyEnabled);
        var issue =
            Assert.Throws<DayByDay.Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException>(() =>
                off.Issue(new([McpScopes.PlanningRead], null), default)
            );
        Assert.Equal("static_key_disabled", issue.Message);
    }
}
