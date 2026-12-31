using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Service;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

[Collection("planning")]
public sealed class OAuthTests(PlanningDatabase database)
{
    private const string Issuer = "https://mcp.example.test";
    private const string Redirect = "https://client.example.test/callback";
    private const string Verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ0123456789";

    private sealed class Server : IDisposable
    {
        private readonly ServiceProvider services;

        public Server(NpgsqlDataSource source, OAuthOptions? options = null, Guid? user = null)
        {
            User = user ?? Guid.NewGuid();
            PlanningDatabase.AddUser(source, User);
            Clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
            services = new ServiceCollection()
                .AddSingleton(source)
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton<ICurrentUser>(new TestUser(User))
                .AddSingleton(options ?? new OAuthOptions { Issuer = Issuer, AuthorizeBase = Issuer })
                .AddSecurityPersistence()
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<OAuthService>())
                .AddScoped<IOAuthService, OAuthService>()
                .BuildServiceProvider();
            Scope = services.CreateScope();
        }

        public Guid User { get; }
        public TestClock Clock { get; }

        // The address of the user who approves in these tests.
        public string Resource => Issuer + McpAddress.Path(User);

        public IServiceScope Scope { get; }
        public IOAuthService Service => Scope.ServiceProvider.GetRequiredService<IOAuthService>();

        public SecurityDbContext Db() =>
            PlanningDatabase.SecurityContext(services.GetRequiredService<NpgsqlDataSource>());

        public void Dispose()
        {
            Scope.Dispose();
            services.Dispose();
        }
    }

    private static string Challenge(string verifier = Verifier) =>
        Convert
            .ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static async Task<string> Register(Server server, string[]? uris = null) =>
        Parse(
                await server.Service.Register(
                    new OAuthRegistrationDto("Test assistant", uris ?? [Redirect], "none", null, null),
                    default
                )
            )
            .GetProperty("client_id")
            .GetString()!;

    private static OAuthAuthorizeRequestDto Authorize(
        string client,
        string? scope = "planning:read",
        string? resource = null,
        string? challenge = null,
        string method = "S256",
        string? redirect = Redirect
    ) => new(client, redirect, "code", scope, "state-1", challenge ?? Challenge(), method, resource);

    // Walks authorize and approve. It returns the code the client would receive.
    private static async Task<string> Approve(Server server, string client, params string[] scopes)
    {
        var location = await server.Service.Authorize(
            Authorize(client, string.Join(' ', scopes), server.Resource),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        var redirect = await server.Service.Decide(id, new OAuthDecisionDto(true, scopes, false), default);
        var query = QueryHelpers.ParseQuery(new Uri(redirect).Query);
        Assert.Equal("state-1", query["state"]);
        Assert.Equal(Issuer, query["iss"]);
        return query["code"]!;
    }

    private static OAuthTokenRequestDto Exchange(string client, string code, string verifier = Verifier) =>
        new("authorization_code", code, Redirect, client, verifier, null, null, null);

    private static OAuthTokenRequestDto Refresh(string client, string token, string? scope = null) =>
        new("refresh_token", null, null, client, null, token, null, scope);

    private static async Task<OAuthException> Fails(Task task)
    {
        var error = await Assert.ThrowsAsync<OAuthException>(() => task);
        return error;
    }

    [PlanningFact]
    public async Task MetadataNamesTheEndpointsTheMethodAndTheResource()
    {
        using var server = new Server(database.Source!);
        var resource = Parse(await server.Service.Metadata(server.User, default));
        Assert.Equal(server.Resource, resource.GetProperty("resource").GetString());
        Assert.Equal(Issuer, resource.GetProperty("authorization_servers")[0].GetString());
        var meta = Parse(await server.Service.Metadata(null, default));
        Assert.Equal(Issuer, meta.GetProperty("issuer").GetString());
        Assert.Equal(Issuer + "/api/oauth/token", meta.GetProperty("token_endpoint").GetString());
        Assert.Equal(Issuer + "/api/oauth/register", meta.GetProperty("registration_endpoint").GetString());
        Assert.Equal(Issuer + "/api/oauth/authorize", meta.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("S256", meta.GetProperty("code_challenge_methods_supported")[0].GetString());
        Assert.Equal("none", meta.GetProperty("token_endpoint_auth_methods_supported")[0].GetString());
        Assert.Equal(
            typeof(McpScopes).GetFields().Select(field => (string)field.GetValue(null)!).Order(),
            meta.GetProperty("scopes_supported").EnumerateArray().Select(scope => scope.GetString()!).Order()
        );
    }

    [PlanningFact]
    public async Task RegistrationAcceptsOnlyPublicClientsWithSafeRedirects()
    {
        using var server = new Server(database.Source!);
        Assert.NotEmpty(await Register(server, ["http://127.0.0.1:8123/cb", "com.example.app:/cb"]));
        foreach (
            var bad in new[]
            {
                "http://client.example.test/cb",
                "javascript:alert(1)",
                "https://client.example.test/cb#fragment",
                "https://user:pass@client.example.test/cb",
                "/relative",
                "",
            }
        )
        {
            var error = await Fails(
                server.Service.Register(new OAuthRegistrationDto("x", [bad], null, null, null), default)
            );
            Assert.Equal("invalid_redirect_uri", error.Error);
        }
        var tooMany = Enumerable.Range(0, 6).Select(n => $"https://c{n}.example.test/cb").ToArray();
        Assert.Equal(
            "invalid_redirect_uri",
            (
                await Fails(
                    server.Service.Register(new OAuthRegistrationDto("x", tooMany, null, null, null), default)
                )
            ).Error
        );
        Assert.Equal(
            "invalid_client_metadata",
            (
                await Fails(
                    server.Service.Register(
                        new OAuthRegistrationDto("x", [Redirect], "client_secret_basic", null, null),
                        default
                    )
                )
            ).Error
        );
        Assert.Equal(
            "invalid_client_metadata",
            (
                await Fails(
                    server.Service.Register(
                        new OAuthRegistrationDto("x", [Redirect], null, ["password"], null),
                        default
                    )
                )
            ).Error
        );
    }

    [PlanningFact]
    public async Task AnAuthorizationNeverRedirectsToAnUnregisteredAddress()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        Assert.Equal(
            "invalid_request",
            (await Fails(server.Service.Authorize(Authorize("nobody"), default))).Error
        );
        Assert.Equal(
            "invalid_request",
            (
                await Fails(
                    server.Service.Authorize(
                        Authorize(client, redirect: "https://evil.example.test/cb"),
                        default
                    )
                )
            ).Error
        );
        // Once the address is trusted, mistakes go back to the client with the state and the issuer.
        async Task<IQueryCollectionLike> Rejected(OAuthAuthorizeRequestDto request)
        {
            var location = await server.Service.Authorize(request, default);
            Assert.StartsWith(Redirect + "?", location);
            return new(QueryHelpers.ParseQuery(new Uri(location).Query));
        }

        var noPkce = await Rejected(Authorize(client, method: "plain"));
        Assert.Equal("invalid_request", noPkce.Get("error"));
        Assert.Equal("state-1", noPkce.Get("state"));
        Assert.Equal(Issuer, noPkce.Get("iss"));
        Assert.Equal("invalid_request", (await Rejected(Authorize(client, challenge: "short"))).Get("error"));
        Assert.Equal(
            "invalid_scope",
            (await Rejected(Authorize(client, scope: "planning:read admin"))).Get("error")
        );
        Assert.Equal(
            "invalid_target",
            (await Rejected(Authorize(client, resource: "https://other.example.test"))).Get("error")
        );
        Assert.Equal(
            "unsupported_response_type",
            (await Rejected(Authorize(client) with { ResponseType = "token" })).Get("error")
        );
    }

    private sealed class IQueryCollectionLike(
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> values
    )
    {
        public string? Get(string name) => values.TryGetValue(name, out var value) ? value.ToString() : null;
    }

    [PlanningFact]
    public async Task TheUserApprovesAndTheClientTradesTheCodeForTokens()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, "planning:read messages:email:read", server.Resource),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        Assert.StartsWith(Issuer + "/#/settings/mcp/connect/", location);

        var pending = await server.Service.Request(id, default);
        Assert.Equal("Test assistant", pending.ClientName);
        Assert.Equal("client.example.test", pending.RedirectHost);
        Assert.Equal(["planning:read", "messages:email:read"], pending.Requested);
        Assert.Equal(13, pending.Available.Length);
        Assert.Contains("messages:reprocess", pending.Available);

        // The user narrows the request to one scope.
        var redirect = await server.Service.Decide(
            id,
            new OAuthDecisionDto(true, [McpScopes.PlanningRead], false),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(redirect).Query)["code"].ToString();
        var tokens = Parse(await server.Service.Token(Exchange(client, code), default));
        Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.Equal(900, tokens.GetProperty("expires_in").GetInt32());
        Assert.Equal("planning:read", tokens.GetProperty("scope").GetString());
        var access = tokens.GetProperty("access_token").GetString()!;
        Assert.Equal(64, access.Length);

        var principal = await server.Service.Authenticate(access, server.User, default);
        Assert.NotNull(principal);
        Assert.Equal(client, principal.ClientId);
        Assert.Equal([McpScopes.PlanningRead], principal.Scopes);
        Assert.Null(await server.Service.Authenticate(new string('a', 64), server.User, default));

        // A request is decided once.
        var again = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Service.Decide(id, new OAuthDecisionDto(true, [McpScopes.PlanningRead], false), default)
        );
        Assert.Equal("oauth_request_missing", again.Message);
    }

    [PlanningFact]
    public async Task DeclinedRequestsReturnAccessDeniedAndGrantNothing()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, "planning:read", server.Resource),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        var redirect = await server.Service.Decide(id, new OAuthDecisionDto(false, []), default);
        var query = QueryHelpers.ParseQuery(new Uri(redirect).Query);
        Assert.Equal("access_denied", query["error"]);
        Assert.False(query.ContainsKey("code"));
        Assert.Equal("state-1", query["state"]);
        Assert.Empty((await server.Service.Connections(default)).Items);

        var second = await server.Service.Authorize(
            Authorize(client, "planning:read", server.Resource),
            default
        );
        var invalid = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Service.Decide(
                second[(second.LastIndexOf('/') + 1)..],
                new OAuthDecisionDto(true, ["root"], false),
                default
            )
        );
        Assert.Equal("invalid_scopes", invalid.Message);
    }

    [PlanningTheory]
    [InlineData(true, "memory_confirmed")]
    [InlineData(false, "memory_declined")]
    public async Task AnApprovalNeedsAnAnswerAboutTheCentralMemoryAndKeepsIt(bool answer, string logged)
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, "planning:read", server.Resource),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Service.Decide(id, new OAuthDecisionDto(true, [McpScopes.PlanningRead]), default)
        );
        Assert.Equal(("central_memory_required", 422), (missing.Message, missing.Status));
        Assert.Empty((await server.Service.Connections(default)).Items);

        // The request is still open, so the same page can send the answer.
        var redirect = await server.Service.Decide(
            id,
            new OAuthDecisionDto(true, [McpScopes.PlanningRead], answer),
            default
        );
        var connection = Assert.Single((await server.Service.Connections(default)).Items);
        Assert.Equal(answer, connection.CentralMemory);
        Assert.Equal(server.Clock.Now, connection.CentralMemoryAskedUtc);
        // The answer adds no permission.
        Assert.Equal([McpScopes.PlanningRead], connection.Scopes);
        var entry = Assert.Single((await server.Service.Audit(default)).Items, item =>
            item.Event.StartsWith("memory_", StringComparison.Ordinal)
        );
        Assert.Equal((logged, "approval"), (entry.Event, entry.Detail));

        var code = QueryHelpers.ParseQuery(new Uri(redirect).Query)["code"].ToString();
        var tokens = Parse(await server.Service.Token(Exchange(client, code), default));
        var principal = await server.Service.Authenticate(
            tokens.GetProperty("access_token").GetString()!,
            server.User,
            default
        );
        Assert.Equal((connection.Id, answer), (principal!.GrantId, principal.CentralMemory));
    }

    [PlanningFact]
    public async Task ARefusalNeedsNoAnswerAboutTheCentralMemory()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, "planning:read", server.Resource),
            default
        );
        var redirect = await server.Service.Decide(
            location[(location.LastIndexOf('/') + 1)..],
            new OAuthDecisionDto(false, []),
            default
        );
        Assert.Contains("error=access_denied", redirect);
        Assert.Empty((await server.Service.Connections(default)).Items);
    }

    [PlanningFact]
    public async Task ACodeWorksOnceAndOnlyWithItsVerifierAndRedirect()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var wrong = await Approve(server, client, McpScopes.PlanningRead);
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Exchange(client, wrong, new string('b', 60)), default))).Error
        );
        Assert.Equal(
            "invalid_grant",
            (
                await Fails(
                    server.Service.Token(
                        Exchange(client, wrong) with
                        {
                            RedirectUri = "https://client.example.test/other",
                        },
                        default
                    )
                )
            ).Error
        );

        var code = await Approve(server, client, McpScopes.PlanningRead);
        var first = Parse(await server.Service.Token(Exchange(client, code), default));
        var access = first.GetProperty("access_token").GetString()!;
        Assert.NotNull(await server.Service.Authenticate(access, server.User, default));
        // Using it again closes everything it opened.
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Exchange(client, code), default))).Error
        );
        Assert.Null(await server.Service.Authenticate(access, server.User, default));
        Assert.Contains((await server.Service.Audit(default)).Items, item => item.Event == "code_reused");

        var late = await Approve(server, client, McpScopes.PlanningRead);
        server.Clock.Advance(TimeSpan.FromSeconds(OAuthOptions.CodeSeconds + 1));
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Exchange(client, late), default))).Error
        );
        Assert.Equal(
            "invalid_client",
            (await Fails(server.Service.Token(Exchange("nobody", late), default))).Error
        );
        Assert.Equal(
            "invalid_target",
            (
                await Fails(
                    server.Service.Token(
                        Exchange(client, late) with
                        {
                            Resource = "https://x.example.test",
                        },
                        default
                    )
                )
            ).Error
        );
        Assert.Equal(
            "unsupported_grant_type",
            (
                await Fails(
                    server.Service.Token(new("password", null, null, client, null, null, null, null), default)
                )
            ).Error
        );
    }

    [PlanningFact]
    public async Task RefreshTokensRotateAndAReplayClosesTheConnection()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var code = await Approve(server, client, McpScopes.PlanningRead, McpScopes.PlanningWrite);
        var first = Parse(await server.Service.Token(Exchange(client, code), default));
        var refresh1 = first.GetProperty("refresh_token").GetString()!;

        // A narrower scope is allowed. A wider one is not.
        Assert.Equal(
            "invalid_scope",
            (
                await Fails(server.Service.Token(Refresh(client, refresh1, "messages:email:read"), default))
            ).Error
        );
        var second = Parse(await server.Service.Token(Refresh(client, refresh1, "planning:read"), default));
        Assert.Equal("planning:read", second.GetProperty("scope").GetString());
        var access2 = second.GetProperty("access_token").GetString()!;
        var refresh2 = second.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(refresh1, refresh2);
        Assert.Equal(
            [McpScopes.PlanningRead],
            (await server.Service.Authenticate(access2, server.User, default))!.Scopes
        );

        // The first refresh token was used. Presenting it again means two parties hold it.
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Refresh(client, refresh1), default))).Error
        );
        Assert.Null(await server.Service.Authenticate(access2, server.User, default));
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Refresh(client, refresh2), default))).Error
        );
        Assert.Empty((await server.Service.Connections(default)).Items);

        var events = (await server.Service.Audit(default)).Items.Select(item => item.Event).ToArray();
        Assert.Contains("refresh_reused", events);
        Assert.Contains("approved", events);
    }

    [PlanningFact]
    public async Task AccessTokensExpireAndRefreshTokensBelongToTheirClient()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var other = await Register(server, ["https://other.example.test/cb"]);
        var tokens = Parse(
            await server.Service.Token(
                Exchange(client, await Approve(server, client, McpScopes.PlanningRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;
        var refresh = tokens.GetProperty("refresh_token").GetString()!;
        Assert.Equal(
            "invalid_grant",
            (await Fails(server.Service.Token(Refresh(other, refresh), default))).Error
        );
        // A refresh token is not an access token.
        Assert.Null(await server.Service.Authenticate(refresh, server.User, default));
        server.Clock.Advance(TimeSpan.FromMinutes(OAuthOptions.AccessMinutes) + TimeSpan.FromSeconds(1));
        Assert.Null(await server.Service.Authenticate(access, server.User, default));
        // The refresh token still works for 30 days, and not longer.
        var renewed = Parse(await server.Service.Token(Refresh(client, refresh), default));
        server.Clock.Advance(TimeSpan.FromDays(OAuthOptions.RefreshDays) + TimeSpan.FromSeconds(1));
        Assert.Equal(
            "invalid_grant",
            (
                await Fails(
                    server.Service.Token(
                        Refresh(client, renewed.GetProperty("refresh_token").GetString()!),
                        default
                    )
                )
            ).Error
        );
    }

    [PlanningFact]
    public async Task RevocationEndsOneTokenOrTheWholeConnection()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var tokens = Parse(
            await server.Service.Token(
                Exchange(client, await Approve(server, client, McpScopes.PlanningRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;
        var refresh = tokens.GetProperty("refresh_token").GetString()!;
        Assert.True(await server.Service.Revoke("unknown", default));
        Assert.True(await server.Service.Revoke(access, default));
        Assert.Null(await server.Service.Authenticate(access, server.User, default));
        // The refresh token still works, then revoking it closes the connection.
        var next = Parse(await server.Service.Token(Refresh(client, refresh), default));
        var refresh2 = next.GetProperty("refresh_token").GetString()!;
        var access2 = next.GetProperty("access_token").GetString()!;
        Assert.True(await server.Service.Revoke(refresh2, default));
        Assert.Null(await server.Service.Authenticate(access2, server.User, default));
        Assert.Empty((await server.Service.Connections(default)).Items);
    }

    [PlanningFact]
    public async Task AMemberCanHandTheirOwnMailToAnAssistant()
    {
        // The assistant reaches this user's own mailbox and nobody else's.
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, McpScopes.EmailRead, server.Resource),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        var redirect = await server.Service.Decide(
            id,
            new OAuthDecisionDto(true, [McpScopes.EmailRead], false),
            default
        );
        Assert.Contains("code=", redirect);
    }

    // Text messages cost money and reach other people, so no assistant gets them without a person choosing them.
    [PlanningFact]
    public async Task TextMessagesAreGivenOnlyWhenTheUserChoosesThem()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        async Task<string> Ask(string? scope)
        {
            var location = await server.Service.Authorize(Authorize(client, scope, server.Resource), default);
            return location[(location.LastIndexOf('/') + 1)..];
        }

        // A client that names no permission asks for the readers that it always asked for.
        var request = await server.Service.Request(await Ask(null), default);
        Assert.NotEmpty(request.Requested);
        Assert.DoesNotContain(request.Requested, scope => scope.StartsWith("messages:sms:"));
        Assert.Superset(
            new HashSet<string> { McpScopes.SmsRead, McpScopes.SmsWrite, McpScopes.SmsSend },
            request.Available.ToHashSet()
        );

        // One that asks for everything still gets only what the person left on.
        var all = string.Join(' ', request.Available);
        var redirect = await server.Service.Decide(
            await Ask(all),
            new OAuthDecisionDto(true, [McpScopes.PlanningRead, McpScopes.SmsRead], false),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(redirect).Query)["code"].ToString();
        var tokens = Parse(await server.Service.Token(Exchange(client, code), default));
        var principal = await server.Service.Authenticate(
            tokens.GetProperty("access_token").GetString()!,
            server.User,
            default
        );
        Assert.Equal([McpScopes.PlanningRead, McpScopes.SmsRead], principal!.Scopes);

        // A connection never grows by itself.
        var wider = Refresh(
            client,
            tokens.GetProperty("refresh_token").GetString()!,
            "planning:read messages:sms:read messages:sms:send"
        );
        Assert.Equal("invalid_scope", (await Fails(server.Service.Token(wider, default))).Error);
    }

    [PlanningFact]
    public async Task TheOwnerListsAndDisconnectsConnections()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var tokens = Parse(
            await server.Service.Token(
                Exchange(client, await Approve(server, client, McpScopes.PlanningRead, McpScopes.MemoryRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;
        var connection = Assert.Single((await server.Service.Connections(default)).Items);
        Assert.Equal("Test assistant", connection.ClientName);
        Assert.Equal([McpScopes.PlanningRead, McpScopes.MemoryRead], connection.Scopes);
        Assert.NotNull(connection.LastUsedUtc);
        Assert.Equal(
            "Test assistant",
            (await server.Service.Authenticate(access, server.User, default))!.ClientName
        );

        Assert.True(await server.Service.Disconnect(connection.Id, default));
        Assert.Null(await server.Service.Authenticate(access, server.User, default));
        Assert.Empty((await server.Service.Connections(default)).Items);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Service.Disconnect(connection.Id, default)
        );
        Assert.Equal("oauth_connection_missing", missing.Message);
        Assert.Contains((await server.Service.Audit(default)).Items, item =>
            item.Event == "revoked" && item.ClientName == "Test assistant"
        );
    }

    [PlanningFact]
    public async Task OnlyHashesAreStoredAndTheAuditLogHoldsNoSecrets()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var code = await Approve(server, client, McpScopes.PlanningRead);
        var tokens = Parse(await server.Service.Token(Exchange(client, code), default));
        var secrets = new[]
        {
            code,
            tokens.GetProperty("access_token").GetString()!,
            tokens.GetProperty("refresh_token").GetString()!,
        };
        await using var db = server.Db();
        var hashes = await db.OAuthTokens.Select(row => row.TokenHash).ToListAsync();
        var codes = await db.OAuthCodes.Select(row => row.CodeHash).ToListAsync();
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, hashes);
            Assert.DoesNotContain(secret, codes);
            Assert.DoesNotContain(await db.OAuthAudit.Select(row => row.Detail).ToListAsync(), detail =>
                detail.Contains(secret)
            );
        }
        Assert.Contains(OAuthHash(secrets[1]), hashes);
    }

    private static string OAuthHash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    [PlanningFact]
    public async Task AConnectionOpensOnlyItsOwnUsersAddress()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var tokens = Parse(
            await server.Service.Token(
                Exchange(client, await Approve(server, client, McpScopes.PlanningRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;

        Assert.NotNull(await server.Service.Authenticate(access, server.User, default));
        Assert.Null(await server.Service.Authenticate(access, Guid.NewGuid(), default));
    }

    [PlanningFact]
    public async Task AResourceNamedAtTheTokenEndpointMustBeTheAddressThatWasApproved()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var elsewhere = Issuer + McpAddress.Path(Guid.NewGuid());
        var code = await Approve(server, client, McpScopes.PlanningRead);

        foreach (
            var resource in new[] { elsewhere, Issuer, "https://x.example.test", Issuer + "/not-a-user" }
        )
        {
            Assert.Equal(
                "invalid_target",
                (
                    await Fails(
                        server.Service.Token(Exchange(client, code) with { Resource = resource }, default)
                    )
                ).Error
            );
        }
        // Naming the approved address, or none, still works with the same code.
        var tokens = Parse(
            await server.Service.Token(Exchange(client, code) with { Resource = server.Resource }, default)
        );
        var refresh = tokens.GetProperty("refresh_token").GetString()!;
        Assert.Equal(
            "invalid_target",
            (
                await Fails(
                    server.Service.Token(Refresh(client, refresh) with { Resource = elsewhere }, default)
                )
            ).Error
        );
        var again = Parse(
            await server.Service.Token(Refresh(client, refresh) with { Resource = server.Resource }, default)
        );
        Assert.Equal(64, again.GetProperty("access_token").GetString()!.Length);
    }

    [PlanningFact]
    public async Task ARequestMadeAtAnotherUsersAddressCannotBeApprovedFromThisAccount()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(
            Authorize(client, resource: Issuer + McpAddress.Path(Guid.NewGuid())),
            default
        );
        var id = location[(location.LastIndexOf('/') + 1)..];
        foreach (
            var answer in new Func<Task>[]
            {
                () => server.Service.Request(id, default),
                () =>
                    server.Service.Decide(
                        id,
                        new OAuthDecisionDto(true, [McpScopes.PlanningRead], false),
                        default
                    ),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(answer);
            Assert.Equal("oauth_address_mismatch", error.Message);
        }
        // The refusal leaves the request pending for the user it belongs to.
        await using var db = server.Db();
        Assert.True(await db.OAuthRequests.AnyAsync(row => row.Id == id));
        Assert.Empty((await server.Service.Connections(default)).Items);
    }

    // A client that names no address gets the address of whoever approves it, and nobody else's.
    [PlanningFact]
    public async Task ARequestThatNamesNoAddressConnectsTheUserWhoApprovesIt()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var location = await server.Service.Authorize(Authorize(client), default);
        var redirect = await server.Service.Decide(
            location[(location.LastIndexOf('/') + 1)..],
            new OAuthDecisionDto(true, [McpScopes.PlanningRead], false),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(redirect).Query)["code"].ToString();
        var tokens = Parse(await server.Service.Token(Exchange(client, code), default));
        var access = tokens.GetProperty("access_token").GetString()!;
        Assert.Equal(server.User, (await server.Service.Authenticate(access, server.User, default))!.UserId);
        Assert.Null(await server.Service.Authenticate(access, Guid.NewGuid(), default));
    }

    [PlanningFact]
    public async Task OnlyACanonicalAddressOnThisHostnameIsAServedResource()
    {
        using var server = new Server(database.Source!);
        var client = await Register(server);
        var user = server.User;
        foreach (
            var resource in new[]
            {
                "https://other.example.test" + McpAddress.Path(user),
                Issuer + McpAddress.Path(user) + "/",
                Issuer + "/" + user.ToString("N"),
                Issuer + "/" + user.ToString("D").ToUpperInvariant(),
                Issuer,
                Issuer + "/",
                Issuer + "/api/mcp",
                Issuer + McpAddress.Path(user) + "?x=1",
            }
        )
        {
            var redirect = await server.Service.Authorize(Authorize(client, resource: resource), default);
            Assert.Equal("invalid_target", QueryHelpers.ParseQuery(new Uri(redirect).Query)["error"]);
        }
    }

    [PlanningFact]
    public async Task TheMetadataOfAnAddressNamesThatAddress()
    {
        using var server = new Server(database.Source!);
        var user = Guid.NewGuid();
        var named = Parse(await server.Service.Metadata(user, default));
        Assert.Equal(Issuer + McpAddress.Path(user), named.GetProperty("resource").GetString());
        Assert.Equal(Issuer, named.GetProperty("authorization_servers")[0].GetString());
    }

    [PlanningFact]
    public async Task ATokenIsOnlyGoodForTheResourceItWasIssuedFor()
    {
        using var first = new Server(database.Source!);
        var client = await Register(first);
        var tokens = Parse(
            await first.Service.Token(
                Exchange(client, await Approve(first, client, McpScopes.PlanningRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;
        Assert.NotNull(await first.Service.Authenticate(access, first.User, default));

        // The same database behind another hostname must not accept it.
        using var other = new Server(
            database.Source!,
            new OAuthOptions
            {
                Issuer = "https://other.example.test",
                AuthorizeBase = "https://other.example.test",
            },
            first.User
        );
        Assert.Null(await other.Service.Authenticate(access, first.User, default));
    }

    [PlanningFact]
    public async Task TurningOAuthOffClosesTheEndpointsAndTheTokens()
    {
        using var on = new Server(database.Source!);
        var client = await Register(on);
        var tokens = Parse(
            await on.Service.Token(
                Exchange(client, await Approve(on, client, McpScopes.PlanningRead)),
                default
            )
        );
        var access = tokens.GetProperty("access_token").GetString()!;

        using var off = new Server(
            database.Source!,
            new OAuthOptions
            {
                Enabled = false,
                Issuer = Issuer,
                AuthorizeBase = Issuer,
            },
            on.User
        );
        Assert.Null(await off.Service.Authenticate(access, on.User, default));
        foreach (
            var call in new Func<Task>[]
            {
                () => off.Service.Metadata(null, default),
                () =>
                    off.Service.Register(
                        new OAuthRegistrationDto("x", [Redirect], null, null, null),
                        default
                    ),
                () => off.Service.Authorize(Authorize(client), default),
                () => off.Service.Token(Refresh(client, "x"), default),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(call);
            Assert.Equal("oauth_disabled", error.Message);
            Assert.Equal(404, error.Status);
        }
    }
}
