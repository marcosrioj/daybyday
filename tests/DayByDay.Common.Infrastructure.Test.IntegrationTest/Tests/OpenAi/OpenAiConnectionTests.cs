using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Extensions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

public sealed class OpenAiConnectionTests : IDisposable
{
    private const string Issued = "issued-client";
    private const string Key = "sk-proj-SYNTHETIC0000000000000000000wxyz";
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly MailClock clock = new(DateTimeOffset.UtcNow);
    private readonly Provider provider;
    private readonly ServiceProvider services;
    private readonly IOpenAiService service;
    private readonly int port;
    private readonly HttpClient browser = new(
        new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }
    );

    public OpenAiConnectionTests()
    {
        provider = new Provider(clock);
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        var store = new PrivateFile(folder);
        var callback = new ChatGptCallback("127.0.0.1", port);
        services = new ServiceCollection()
            .AddOpenAiBusiness()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(store)
            .AddSingleton(callback)
            .AddSingleton(_ => new ChatGptAccount(store, clock, new HttpClient(provider, false), callback))
            .AddSingleton(_ => new ChatGptCatalog(new HttpClient(provider, false)))
            .AddSingleton(_ => new PlatformCatalog(new HttpClient(provider, false)))
            .AddSingleton(_ => new OpenAiResponses(new HttpClient(provider, false)))
            .BuildServiceProvider();
        service = services.CreateScope().ServiceProvider.GetRequiredService<IOpenAiService>();
    }

    public void Dispose()
    {
        browser.Dispose();
        services.Dispose();
        Directory.Delete(folder, true);
    }

    private string Profile => File.ReadAllText(Path.Combine(folder, "chatgpt.json"));

    private static readonly OpenAiPrompt Prompt = new(
        "Return JSON.",
        "Synthetic input.",
        "sample_schema",
        new JsonObject { ["type"] = "object" }
    );

    private async Task<string> Failure(Func<Task> action) =>
        (await Assert.ThrowsAsync<ApiErrorException>(action)).Message;

    private async Task<Dictionary<string, Microsoft.Extensions.Primitives.StringValues>> SignIn()
    {
        var url = new Uri(await service.BeginChatGpt(default));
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
        var before = await service.Status(default);
        Assert.Equal(
            ("chatgpt", false, "chatgpt_disconnected"),
            (before.Provider, before.Ready, before.Problem)
        );
        Assert.False(before.ChatGpt.Connected);
        var query = await SignIn();
        Assert.Equal(ChatGptAccount.Dynamic, query["client_id"].ToString());
        Assert.Equal("DayByDay", query["agent_name_hint"].ToString());
        Assert.Equal($"http://127.0.0.1:{port}/auth/callback", query["redirect_uri"].ToString());
        Assert.Equal(ChatGptAccount.Resource, query["resource"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Contains(ChatGptAccount.PlanScope, query["scope"].ToString().Split(' '));
        Assert.StartsWith("urn:uuid:", query["ext_agent_host_id"].ToString());

        var current = await service.Status(default);
        Assert.Equal((false, "openai_model_required"), (current.Ready, current.Problem));
        var status = current.ChatGpt;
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
        Assert.DoesNotContain("refresh-1", JsonSerializer.Serialize(current));

        // A later sign-in reuses the issued client and its host ID.
        var again = new Uri(await service.BeginChatGpt(default));
        var next = QueryHelpers.ParseQuery(again.Query);
        Assert.Equal(Issued, next["client_id"].ToString());
        Assert.False(next.ContainsKey("agent_name_hint"));
        Assert.Equal(query["ext_agent_host_id"], next["ext_agent_host_id"]);
        Assert.True(await service.DisconnectChatGpt(default));
        Assert.Equal("refresh-1", provider.Revoked);
        Assert.False((await service.Status(default)).ChatGpt.Connected);
        Assert.DoesNotContain("refresh-1", Profile);
        Assert.DoesNotContain("access-1", Profile);
    }

    [Fact]
    public async Task ModelChoiceUsesTheAccountCatalogueAndRequestsStayStrict()
    {
        await SignIn();
        var prompt = Prompt;
        Assert.Equal("openai_model_required", await Failure(() => service.Respond(prompt, default)));
        var models = await service.Models(OpenAiProviders.ChatGpt, default);
        Assert.Equal(["sample-large", "sample-mini"], models.Select(model => model.Id));
        Assert.Equal("openai_provider_invalid", await Failure(() => service.Models("other", default)));
        foreach (
            var invalid in new OpenAiSettingsRequestDto[]
            {
                new(OpenAiProviders.ChatGpt, "unknown", null),
                new(OpenAiProviders.ChatGpt, "sample-mini", "high"),
                new(OpenAiProviders.ChatGpt, "sample-mini", null),
            }
        )
        {
            Assert.Equal("openai_model_invalid", await Failure(() => service.Configure(invalid, default)));
        }
        Assert.Equal(
            "openai_provider_invalid",
            await Failure(() => service.Configure(new("other", "sample-mini", "low"), default))
        );
        Assert.True(await service.Configure(new(OpenAiProviders.ChatGpt, "sample-mini", "low"), default));
        var configured = await service.Status(default);
        Assert.Equal(
            ("chatgpt", true, (string?)null),
            (configured.Provider, configured.Ready, configured.Problem)
        );
        Assert.Equal(("sample-mini", "low"), (configured.ChatGpt.Model, configured.ChatGpt.Effort));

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
        await service.Models(OpenAiProviders.ChatGpt, default);
        Assert.Equal("Bearer access-2", provider.LastAuthorization);
        Assert.Contains("refresh-2", Profile);
        provider.RefreshError = "refresh_token_reused";
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(
            "chatgpt_reconnect",
            await Failure(() => service.Models(OpenAiProviders.ChatGpt, default))
        );
        Assert.False((await service.Status(default)).ChatGpt.Connected);
        Assert.DoesNotContain("refresh-2", Profile);
    }

    [Fact]
    public async Task AMembersKeyAndChoiceStayTheirOwnAndNeverReachTheOwnersPlan()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        // The owner is signed in with ChatGPT.
        await SignIn();
        Assert.True(await service.Configure(new(OpenAiProviders.ChatGpt, "sample-mini", "low"), default));
        var member = Guid.NewGuid();
        using var memberServices = new ServiceCollection()
            .AddOpenAiBusiness()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(new OpenAiFiles(folder))
            .AddSingleton<ICurrentUser>(new TestUser(member))
            .AddSingleton(_ => new PlatformCatalog(new HttpClient(provider, false)))
            .AddSingleton(_ => new OpenAiResponses(new HttpClient(provider, false)))
            .BuildServiceProvider();
        var theirs = memberServices.CreateScope().ServiceProvider.GetRequiredService<IOpenAiService>();

        // The member sees none of the owner's sign-in and starts on the API key connection.
        var fresh = await theirs.Status(default);
        Assert.Equal(("platform", false), (fresh.Provider, fresh.Ready));
        Assert.Equal((false, null), (fresh.ChatGpt.Connected, fresh.ChatGpt.Email));
        // ChatGPT is the owner's: the member cannot sign in, disconnect, pick it or list its models.
        foreach (
            var attempt in new Func<Task>[]
            {
                () => theirs.BeginChatGpt(default),
                () => theirs.DisconnectChatGpt(default),
                () => theirs.Configure(new(OpenAiProviders.ChatGpt, "sample-mini", "low"), default),
                () => theirs.Models(OpenAiProviders.ChatGpt, default),
            }
        )
        {
            var denied = await Assert.ThrowsAsync<ApiErrorException>(attempt);
            Assert.Equal(("owner_only", 403), (denied.Message, denied.Status));
        }
        Assert.True((await service.Status(default)).ChatGpt.Connected);

        // Their own key and model are kept in a private folder of their own, apart from the owner's files.
        Assert.True(await theirs.SavePlatformKey(new(Key), default));
        Assert.True(await theirs.Configure(new(OpenAiProviders.Platform, "gpt-9-sample", "low"), default));
        var mine = await theirs.Status(default);
        Assert.Equal(("platform", true, (string?)null), (mine.Provider, mine.Ready, mine.Problem));
        var memberFile = Path.Combine(folder, "users", member.ToString("N"), "platform.json");
        Assert.True(File.Exists(memberFile));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(memberFile));
        Assert.False(File.Exists(Path.Combine(folder, "platform.json")));
        Assert.False((await service.Status(default)).Platform.Connected);
        Assert.Equal("""{"ok":true}""", await theirs.Respond(Prompt, default));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);

        // A backup choice taken by the member holds only their key settings, and restoring it never touches the owner.
        var choice = await theirs.CaptureChoice(default);
        Assert.Equal((null, null), (choice.ChatGptModel, choice.ChatGptEffort));
        Assert.True(
            await theirs.RestoreChoice(
                new OpenAiChoiceDto(OpenAiProviders.ChatGpt, "other-plan", "low", "gpt-9-sample", "low"),
                default
            )
        );
        Assert.Equal(
            ("sample-mini", "low"),
            ((await service.Status(default)).ChatGpt.Model, (await service.Status(default)).ChatGpt.Effort)
        );
        Assert.Equal("platform", (await theirs.Status(default)).Provider);

        // Removing the member removes their key and choice and nothing of the owner's.
        await new OpenAiEraser(new OpenAiFiles(folder)).Erase(member, default);
        Assert.False(File.Exists(memberFile));
        Assert.False(Directory.Exists(Path.GetDirectoryName(memberFile)));
        Assert.True((await service.Status(default)).ChatGpt.Connected);
    }

    [Fact]
    public async Task APlatformKeyIsCheckedKeptPrivateAndSelectedWithItsModel()
    {
        await SignIn();
        Assert.True(await service.Configure(new(OpenAiProviders.ChatGpt, "sample-mini", "low"), default));
        var platformFile = Path.Combine(folder, "platform.json");

        // A malformed key never reaches OpenAI. A refused key is not saved.
        var calls = provider.Calls;
        Assert.Equal(
            "openai_key_invalid",
            await Failure(() => service.SavePlatformKey(new("not-a-key"), default))
        );
        Assert.Equal(calls, provider.Calls);
        provider.RejectKey = true;
        Assert.Equal("openai_key_invalid", await Failure(() => service.SavePlatformKey(new(Key), default)));
        Assert.False(File.Exists(platformFile));
        provider.RejectKey = false;
        Assert.Equal(
            "openai_key_required",
            await Failure(() => service.Models(OpenAiProviders.Platform, default))
        );

        Assert.True(await service.SavePlatformKey(new($"  {Key} "), default));
        var saved = await service.Status(default);
        Assert.Equal("chatgpt", saved.Provider);
        Assert.Equal((true, "wxyz"), (saved.Platform.Connected, saved.Platform.KeyHint));
        Assert.Equal(clock.Now, saved.Platform.SavedUtc);
        Assert.DoesNotContain(Key, JsonSerializer.Serialize(saved));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(platformFile));
        }

        var models = await service.Models(OpenAiProviders.Platform, default);
        Assert.Equal(["gpt-9-sample", "gpt-4o-sample"], models.Select(model => model.Id));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);
        Assert.Equal(
            "openai_model_invalid",
            await Failure(() =>
                service.Configure(new(OpenAiProviders.Platform, "gpt-4o-sample", "low"), default)
            )
        );
        // The list has no efforts per model, so the save asks OpenAI once.
        provider.RejectEffort = "max";
        Assert.Equal(
            "openai_model_invalid",
            await Failure(() =>
                service.Configure(new(OpenAiProviders.Platform, "gpt-9-sample", "max"), default)
            )
        );
        Assert.Equal("chatgpt", (await service.Status(default)).Provider);
        Assert.True(await service.Configure(new(OpenAiProviders.Platform, "gpt-9-sample", "low"), default));
        Assert.Equal(
            "daybyday_model_check",
            provider.LastResponse!["text"]!["format"]!["name"]!.GetValue<string>()
        );
        var platform = await service.Status(default);
        Assert.Equal(
            ("platform", true, (string?)null),
            (platform.Provider, platform.Ready, platform.Problem)
        );
        Assert.Equal(("gpt-9-sample", "low"), (platform.Platform.Model, platform.Platform.Effort));
        Assert.Equal(("sample-mini", "low"), (platform.ChatGpt.Model, platform.ChatGpt.Effort));

        // Requests use the same body through the selected connection.
        Assert.Equal("""{"ok":true}""", await service.Respond(Prompt, default));
        Assert.Equal("Bearer " + Key, provider.LastAuthorization);
        Assert.Equal("gpt-9-sample", provider.LastResponse!["model"]!.GetValue<string>());
        Assert.Equal("low", provider.LastResponse!["reasoning"]!["effort"]!.GetValue<string>());
        Assert.False(provider.LastResponse!["store"]!.GetValue<bool>());
        provider.Quota = true;
        var quota = await Assert.ThrowsAsync<ApiErrorException>(() => service.Respond(Prompt, default));
        Assert.Equal(("openai_quota", 429), (quota.Message, quota.Status));
        provider.Quota = false;

        // Removing the key keeps the model and reports what the selected connection needs.
        Assert.True(await service.RemovePlatformKey(default));
        var removed = await service.Status(default);
        Assert.Equal(
            ("platform", false, "openai_key_required"),
            (removed.Provider, removed.Ready, removed.Problem)
        );
        Assert.Equal(
            (false, (string?)null, "gpt-9-sample"),
            (removed.Platform.Connected, removed.Platform.KeyHint, removed.Platform.Model)
        );
        Assert.DoesNotContain(Key, File.ReadAllText(platformFile));
        Assert.Equal("openai_key_required", await Failure(() => service.Respond(Prompt, default)));

        // Saving the plan's model selects the plan again.
        Assert.True(await service.Configure(new(OpenAiProviders.ChatGpt, "sample-mini", "low"), default));
        Assert.True((await service.Status(default)).Ready);
        Assert.Equal("""{"ok":true}""", await service.Respond(Prompt, default));
        Assert.Equal("Bearer access-1", provider.LastAuthorization);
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
        public int Calls { get; private set; }
        public bool RejectKey { get; set; }
        public string? RejectEffort { get; set; }
        public bool Quota { get; set; }

        private bool Platform(HttpRequestMessage request) =>
            request.Headers.Authorization?.Parameter?.StartsWith("sk-", StringComparison.Ordinal) == true;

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
            Calls++;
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
                case "https://api.openai.com/v1/models" when Platform(request):
                    LastAuthorization = request.Headers.Authorization!.ToString();
                    return RejectKey
                        ? Json(new { error = new { code = "invalid_api_key" } }, HttpStatusCode.Unauthorized)
                        : Json(
                            new
                            {
                                data = new object[]
                                {
                                    new { id = "gpt-4o-sample", created = 100 },
                                    new { id = "gpt-9-sample", created = 200 },
                                    new { id = "gpt-9-sample-tts", created = 300 },
                                },
                            }
                        );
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
                    if (Quota)
                    {
                        return Json(
                            new { error = new { code = "insufficient_quota" } },
                            HttpStatusCode.TooManyRequests
                        );
                    }
                    if (
                        RejectEffort != null
                        && LastResponse!["reasoning"]?["effort"]?.GetValue<string>() == RejectEffort
                    )
                    {
                        return Json(
                            new { error = new { code = "unsupported_value" } },
                            HttpStatusCode.BadRequest
                        );
                    }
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
