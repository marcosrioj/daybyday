using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.ChatGpt.Abstractions;
using DayByDay.Assistant.Business.ChatGpt.Extensions;
using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Models.Assistant.Dtos.ChatGpt;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.ChatGpt;

public sealed class ChatGptAccountTests : IDisposable
{
    private const string Issued = "issued-client";
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly MailClock clock = new(DateTimeOffset.UtcNow);
    private readonly Provider provider;
    private readonly ServiceProvider services;
    private readonly IChatGptService service;
    private readonly int port;
    private readonly HttpClient browser = new(
        new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }
    );

    public ChatGptAccountTests()
    {
        provider = new Provider(clock);
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        var store = new ChatGptStore(folder);
        var callback = new ChatGptCallback("127.0.0.1", port);
        services = new ServiceCollection()
            .AddChatGptBusiness()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(store)
            .AddSingleton(callback)
            .AddSingleton(_ => new ChatGptAccount(store, clock, new HttpClient(provider, false), callback))
            .AddSingleton(_ => new ChatGptCatalog(new HttpClient(provider, false)))
            .AddSingleton(_ => new ChatGptResponses(new HttpClient(provider, false)))
            .BuildServiceProvider();
        service = services.CreateScope().ServiceProvider.GetRequiredService<IChatGptService>();
    }

    public void Dispose()
    {
        browser.Dispose();
        services.Dispose();
        Directory.Delete(folder, true);
    }

    private string Profile => File.ReadAllText(Path.Combine(folder, "chatgpt.json"));

    private async Task<Dictionary<string, Microsoft.Extensions.Primitives.StringValues>> SignIn()
    {
        var url = new Uri(await service.Begin(default));
        Assert.Equal(ChatGptAccount.AuthorizeUrl, url.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(url.Query);
        provider.Expect(query);
        using var wrong = await browser.GetAsync(
            Callback("wrong-state-wrong-state-wrong-state-wrong-st", "code-1")
        );
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var other = await browser.GetAsync($"http://127.0.0.1:{port}/other");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        using var done = await browser.GetAsync(Callback(query["state"].ToString(), "code-1"));
        Assert.Equal(HttpStatusCode.Found, done.StatusCode);
        Assert.Equal(ChatGptAccount.Workspace, done.Headers.Location!.OriginalString);
        Assert.Equal("no-referrer", done.Headers.GetValues("Referrer-Policy").Single());
        await Assert.ThrowsAnyAsync<HttpRequestException>(() =>
            browser.GetAsync(Callback(query["state"].ToString(), "code-1"))
        );
        return query;
    }

    private string Callback(string state, string code) =>
        $"http://127.0.0.1:{port}/auth/callback?code={code}&state={state}&client_id={Issued}";

    [Fact]
    public async Task SignInUsesALoopbackCallbackAndKeepsTokensPrivate()
    {
        Assert.False((await service.Status(default)).Connected);
        var query = await SignIn();
        Assert.Equal(ChatGptAccount.Dynamic, query["client_id"].ToString());
        Assert.Equal("DayByDay", query["agent_name_hint"].ToString());
        Assert.Equal($"http://127.0.0.1:{port}/auth/callback", query["redirect_uri"].ToString());
        Assert.Equal(ChatGptAccount.Resource, query["resource"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Contains(ChatGptAccount.PlanScope, query["scope"].ToString().Split(' '));
        Assert.StartsWith("urn:uuid:", query["ext_agent_host_id"].ToString());

        var status = await service.Status(default);
        Assert.True(status.Connected);
        Assert.True(status.PlanEnabled);
        Assert.Equal("owner@example.test", status.Email);
        Assert.Null(status.Model);
        Assert.Null(status.SignInError);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(folder, "chatgpt.json"))
            );
        }
        Assert.DoesNotContain("refresh-1", JsonSerializer.Serialize(status));

        // A later sign-in reuses the issued client and its host ID.
        var again = new Uri(await service.Begin(default));
        var next = QueryHelpers.ParseQuery(again.Query);
        Assert.Equal(Issued, next["client_id"].ToString());
        Assert.False(next.ContainsKey("agent_name_hint"));
        Assert.Equal(query["ext_agent_host_id"], next["ext_agent_host_id"]);
        Assert.True(await service.Disconnect(default));
        Assert.Equal("refresh-1", provider.Revoked);
        Assert.False((await service.Status(default)).Connected);
        Assert.DoesNotContain("refresh-1", Profile);
        Assert.DoesNotContain("access-1", Profile);
    }

    [Fact]
    public async Task ModelChoiceUsesTheAccountCatalogueAndRequestsStayStrict()
    {
        await SignIn();
        var prompt = new ChatGptPrompt(
            "Return JSON.",
            "Synthetic input.",
            "sample_schema",
            new JsonObject { ["type"] = "object" }
        );
        Assert.Equal(
            "chatgpt_model_required",
            (await Assert.ThrowsAsync<ApiErrorException>(() => service.Respond(prompt, default))).Message
        );
        var models = await service.Models(default);
        Assert.Equal(["sample-large", "sample-mini"], models.Select(model => model.Id));
        foreach (
            var invalid in new ChatGptSettingsRequestDto[]
            {
                new("unknown", null),
                new("sample-mini", "high"),
                new("sample-mini", null),
            }
        )
        {
            Assert.Equal(
                "chatgpt_model_invalid",
                (
                    await Assert.ThrowsAsync<ApiErrorException>(() => service.Configure(invalid, default))
                ).Message
            );
        }
        Assert.True(await service.Configure(new("sample-mini", "low"), default));
        Assert.Equal(
            ("sample-mini", "low"),
            ((await service.Status(default)).Model, (await service.Status(default)).Effort)
        );

        Assert.Equal("""{"ok":true}""", await service.Respond(prompt, default));
        var body = provider.LastResponse!;
        Assert.Equal("sample-mini", body["model"]!.GetValue<string>());
        Assert.Equal("low", body["reasoning"]!["effort"]!.GetValue<string>());
        Assert.False(body["store"]!.GetValue<bool>());
        Assert.True(body["stream"]!.GetValue<bool>());
        Assert.True(body["text"]!["format"]!["strict"]!.GetValue<bool>());
        Assert.Equal("Bearer access-1", provider.LastAuthorization);

        // Access tokens renew with rotation. A reused refresh token ends the connection.
        clock.Now = clock.Now.AddHours(2);
        await service.Models(default);
        Assert.Equal("Bearer access-2", provider.LastAuthorization);
        Assert.Contains("refresh-2", Profile);
        provider.RefreshError = "refresh_token_reused";
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(
            "chatgpt_reconnect",
            (await Assert.ThrowsAsync<ApiErrorException>(() => service.Models(default))).Message
        );
        Assert.False((await service.Status(default)).Connected);
        Assert.DoesNotContain("refresh-2", Profile);
    }

    private sealed class Provider(MailClock clock) : HttpMessageHandler
    {
        private readonly RSA key = RSA.Create(2048);
        private string? nonce;
        private string? challenge;
        private string? redirect;
        private int refreshes;

        public string? Revoked { get; private set; }
        public string? RefreshError { get; set; }
        public JsonNode? LastResponse { get; private set; }
        public string? LastAuthorization { get; private set; }

        public void Expect(Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query)
        {
            nonce = query["nonce"];
            challenge = query["code_challenge"];
            redirect = query["redirect_uri"];
        }

        private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = JsonContent.Create(body) };

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var url = request.RequestUri!.AbsoluteUri;
            switch (url)
            {
                case "https://auth.openai.com/.well-known/openid-configuration":
                    return Json(
                        new
                        {
                            issuer = "https://auth.openai.com",
                            jwks_uri = "https://auth.openai.com/.well-known/jwks.json",
                            revocation_endpoint = "https://auth.openai.com/oauth/revoke",
                        }
                    );
                case "https://auth.openai.com/.well-known/jwks.json":
                    var parameters = key.ExportParameters(false);
                    return Json(
                        new
                        {
                            keys = new[]
                            {
                                new
                                {
                                    kty = "RSA",
                                    kid = "fixture",
                                    alg = "RS256",
                                    use = "sig",
                                    n = Base64UrlEncoder.Encode(parameters.Modulus),
                                    e = Base64UrlEncoder.Encode(parameters.Exponent),
                                },
                            },
                        }
                    );
                case ChatGptAccount.TokenUrl:
                    return Token(QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct)));
                case "https://auth.openai.com/oauth/revoke":
                    var revoke = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
                    Assert.Equal(
                        ("refresh_token", Issued),
                        (revoke["token_type_hint"].ToString(), revoke["client_id"].ToString())
                    );
                    Revoked = revoke["token"];
                    return new HttpResponseMessage(HttpStatusCode.OK);
                case "https://api.openai.com/v1/models":
                    LastAuthorization = request.Headers.Authorization!.ToString();
                    return Json(
                        new
                        {
                            models = new object[]
                            {
                                new
                                {
                                    slug = "sample-large",
                                    visibility = "list",
                                    supported_reasoning_levels = new[] { "medium", "high" },
                                },
                                new
                                {
                                    slug = "sample-mini",
                                    visibility = "list",
                                    supported_reasoning_levels = new[] { "low", "medium" },
                                },
                            },
                        }
                    );
                case "https://api.openai.com/v1/responses":
                    LastAuthorization = request.Headers.Authorization!.ToString();
                    LastResponse = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct));
                    var events =
                        "data: "
                        + JsonSerializer.Serialize(
                            new
                            {
                                type = "response.completed",
                                response = new
                                {
                                    status = "completed",
                                    output = new[]
                                    {
                                        new
                                        {
                                            type = "message",
                                            role = "assistant",
                                            content = new[]
                                            {
                                                new { type = "output_text", text = """{"ok":true}""" },
                                            },
                                        },
                                    },
                                },
                            }
                        )
                        + "\n\n";
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(events, Encoding.UTF8, "text/event-stream"),
                    };
                default:
                    throw new InvalidOperationException("Unexpected provider request.");
            }
        }

        private HttpResponseMessage Token(
            Dictionary<string, Microsoft.Extensions.Primitives.StringValues> form
        )
        {
            Assert.Equal(Issued, form["client_id"].ToString());
            Assert.Equal(ChatGptAccount.Resource, form["resource"].ToString());
            if (form["grant_type"] == "authorization_code")
            {
                Assert.Equal("code-1", form["code"].ToString());
                Assert.Equal(redirect, form["redirect_uri"].ToString());
                Assert.Equal(
                    challenge,
                    Base64UrlEncoder.Encode(
                        SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))
                    )
                );
                return Issue(1, nonce);
            }
            Assert.Equal("refresh_token", form["grant_type"].ToString());
            Assert.Equal($"refresh-{refreshes + 1}", form["refresh_token"].ToString());
            return RefreshError is { } error
                ? Json(new { error }, HttpStatusCode.BadRequest)
                : Issue(refreshes + 2, null);
        }

        private HttpResponseMessage Issue(int generation, string? expected)
        {
            refreshes = generation - 1;
            var now = clock.GetUtcNow().UtcDateTime;
            var claims = new Dictionary<string, object>
            {
                ["email"] = "owner@example.test",
                ["sub"] = "user-1",
            };
            if (expected != null)
            {
                claims["nonce"] = expected;
            }
            var identity = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(
                new SecurityTokenDescriptor
                {
                    Issuer = ChatGptAccount.Issuer,
                    Audience = Issued,
                    IssuedAt = now,
                    NotBefore = now,
                    Expires = now.AddHours(1),
                    Claims = claims,
                    SigningCredentials = new SigningCredentials(
                        new RsaSecurityKey(key) { KeyId = "fixture" },
                        SecurityAlgorithms.RsaSha256
                    ),
                }
            );
            return Json(
                new
                {
                    access_token = $"access-{generation}",
                    token_type = "Bearer",
                    expires_in = 3600,
                    refresh_token = $"refresh-{generation}",
                    scope = "openid profile email offline_access resource.invoke " + ChatGptAccount.PlanScope,
                    id_token = identity,
                }
            );
        }

        protected override void Dispose(bool disposing)
        {
            key.Dispose();
            base.Dispose(disposing);
        }
    }
}
