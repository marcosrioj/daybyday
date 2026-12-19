using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class GoogleConnectionTests : IDisposable
{
    private const string Client = "fixture-2026.apps.googleusercontent.com";
    private const string OccurrenceClient = "fixture-occurrences.apps.googleusercontent.com";
    private const string OccurrenceScope = "https://www.googleapis.com/auth/tasks.readonly";
    private const string Email = "daybyday.test.fixture@gmail.com";
    private const string Scopes = GoogleCalendarGrant.Scope + " " + GoogleCalendarGrant.TasksScope;
    private const string MailScopes =
        GoogleCalendarGrant.MailSendScope + " " + GoogleCalendarGrant.MailReadScope;
    private const string ManagedMailScopes = MailScopes + " " + GoogleCalendarGrant.MailModifyScope;
    private const string Local = "localhost:7443";
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly Clock clock = new();
    private readonly Provider provider = new();
    private readonly GoogleGrantStore grants;
    private readonly ServiceProvider services;
    private readonly ISessionService session;
    private readonly GoogleClientRequestDto request = new()
    {
        ClientId = Client,
        ClientSecret = "fixture-secret",
    };
    private readonly GoogleClientRequestDto occurrenceRequest = new()
    {
        TaskOccurrences = true,
        ClientId = OccurrenceClient,
        ClientSecret = "occurrence-fixture-secret",
    };
    private string GrantPath => Path.Combine(folder, GoogleCalendarGrant.FileName);
    private string ClientPath => Path.Combine(folder, "google-client.json");
    private string OccurrenceGrantPath => Path.Combine(folder, "google-occurrences-refresh.json");
    private string OccurrenceClientPath => Path.Combine(folder, "google-occurrences-client.json");

    public GoogleConnectionTests()
    {
        File.WriteAllText(Path.Combine(folder, "owner-email"), Email);
        grants = new GoogleGrantStore(new Machine(folder), folder);
        services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IGoogleConnection>(_ => new GoogleConnection(
                grants,
                clock,
                new HttpClient(provider)
            ))
            .AddSessionBusiness()
            .BuildServiceProvider();
        session = services.GetRequiredService<ISessionService>();
    }

    [Fact]
    public async Task WorkspaceOpensWithoutGoogleConfigurationOrProviderCalls()
    {
        var before = await session.Get("token", default);
        Assert.False(before.Connected);
        Assert.False(before.Configured);
        Assert.False(before.OccurrencesConfigured);
        Assert.False(before.OccurrencesConnected);
        Assert.Null(before.Email);
        Assert.Equal("token", before.Csrf);
        await Assert.ThrowsAsync<ApiErrorException>(() => session.Begin(new(), "browser", default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Begin(new GoogleClientRequestDto { ClientId = Client }, "browser", default)
        );
        Assert.Equal(0, provider.Exchanges);
    }

    [Fact]
    public async Task OccurrencesRequireASeparateReadOnlyConsentAndDisconnectRemovesBothGrants()
    {
        await InvalidOccurrenceClient(occurrenceRequest);
        var first = await Begin();
        Assert.True(await session.Complete("browser", first, first, default));
        var primary = await File.ReadAllTextAsync(GrantPath);
        await InvalidOccurrenceClient(
            new GoogleClientRequestDto
            {
                ClientId = Client,
                ClientSecret = request.ClientSecret,
                TaskOccurrences = true,
            }
        );
        var state = await Begin(occurrenceRequest);
        Assert.False(File.Exists(OccurrenceClientPath));
        await Denied(state, "other-browser");
        Assert.True(await session.Complete("browser", state, state, default));
        await Denied(state);
        await InvalidOccurrenceClient(
            new GoogleClientRequestDto
            {
                ClientId = OccurrenceClient,
                ClientSecret = occurrenceRequest.ClientSecret,
            }
        );
        Assert.Equal(2, provider.Exchanges);
        Assert.Equal(primary, await File.ReadAllTextAsync(GrantPath));
        var status = await session.Get("csrf", default);
        Assert.True(status.Connected);
        Assert.True(status.OccurrencesConfigured);
        Assert.True(status.OccurrencesConnected);
        Assert.Equal(Email, status.Email);
        if (!OperatingSystem.IsWindows())
        {
            foreach (var path in new[] { OccurrenceGrantPath, OccurrenceClientPath })
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }
        }
        var grant = JsonSerializer.Deserialize<GoogleCalendarGrant>(
            await File.ReadAllTextAsync(OccurrenceGrantPath)
        )!;
        Assert.Equal(OccurrenceClient, grant.ClientId);
        Assert.Equal("owner-id", grant.Subject);
        Assert.Equal(Email, grant.Email);
        Assert.Equal("occurrence-fixture-refresh", grant.RefreshToken);
        var reconnect = await Begin(new() { TaskOccurrences = true });
        Assert.True(await session.Complete("browser", reconnect, reconnect, default));
        Assert.True(await session.Disconnect(default));
        Assert.False(File.Exists(GrantPath));
        Assert.False(File.Exists(OccurrenceGrantPath));
        var after = await session.Get("csrf", default);
        Assert.False(after.Connected);
        Assert.False(after.OccurrencesConnected);
        Assert.True(after.Configured);
        Assert.True(after.OccurrencesConfigured);
        await InvalidOccurrenceClient(new() { TaskOccurrences = true });
    }

    [Theory]
    [InlineData("subject-change")]
    [InlineData("other-email")]
    [InlineData("unverified")]
    [InlineData("audience")]
    [InlineData("missing-scope")]
    [InlineData("excess-scope")]
    [InlineData("provider-error")]
    public async Task RejectedOccurrenceConsentPreservesThePrimaryConnection(string error)
    {
        var first = await Begin();
        Assert.True(await session.Complete("browser", first, first, default));
        var client = await File.ReadAllTextAsync(ClientPath);
        var grant = await File.ReadAllTextAsync(GrantPath);
        provider.Error = error;
        await Denied(await Begin(occurrenceRequest));
        Assert.Equal(client, await File.ReadAllTextAsync(ClientPath));
        Assert.Equal(grant, await File.ReadAllTextAsync(GrantPath));
        Assert.False(File.Exists(OccurrenceClientPath));
        Assert.False(File.Exists(OccurrenceGrantPath));
        var status = await session.Get("csrf", default);
        Assert.True(status.Connected);
        Assert.False(status.OccurrencesConnected);
        Assert.False(status.OccurrencesConfigured);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CorruptOccurrenceFilesLeaveThePrimaryConnectionUsable(bool client)
    {
        var first = await Begin();
        Assert.True(await session.Complete("browser", first, first, default));
        var extra = await Begin(occurrenceRequest);
        Assert.True(await session.Complete("browser", extra, extra, default));
        await File.WriteAllTextAsync(client ? OccurrenceClientPath : OccurrenceGrantPath, "{");
        var status = await session.Get("csrf", default);
        Assert.True(status.Connected);
        Assert.Equal(Email, status.Email);
        Assert.False(status.OccurrencesConnected);
        Assert.Equal(!client, status.OccurrencesConfigured);
        var primary = await File.ReadAllTextAsync(GrantPath);
        var repair = await Begin(client ? occurrenceRequest : new() { TaskOccurrences = true });
        Assert.True(await session.Complete("browser", repair, repair, default));
        Assert.True((await session.Get("csrf", default)).OccurrencesConnected);
        Assert.Equal(primary, await File.ReadAllTextAsync(GrantPath));
        Assert.True(await session.Disconnect(default));
        Assert.False(File.Exists(OccurrenceGrantPath));
    }

    [Fact]
    public async Task OccurrenceCredentialsNeverUseThePrimaryTokenAndRecheckThePrimaryGrant()
    {
        var first = await Begin();
        Assert.True(await session.Complete("browser", first, first, default));
        using var credentials = new GoogleOccurrenceCredentials(
            grants,
            clock,
            new HttpClient(provider, disposeHandler: false)
        );
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(0, provider.Refreshes);
        var extra = await Begin(occurrenceRequest);
        Assert.True(await session.Complete("browser", extra, extra, default));
        Assert.Equal("occurrence-fixture-access", await credentials.GetAccessToken(default));
        Assert.Equal("occurrence-fixture-access", await credentials.GetAccessToken(default));
        Assert.Equal(1, provider.Refreshes);
        File.Delete(GrantPath);
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(1, provider.Refreshes);
    }

    [Fact]
    public async Task DisconnectDuringOccurrenceConsentCannotResurrectAccess()
    {
        var first = await Begin();
        Assert.True(await session.Complete("browser", first, first, default));
        var extra = await Begin(occurrenceRequest);
        provider.BeforeResponse = async () =>
        {
            await session.Disconnect(default);
        };
        await Denied(extra);
        Assert.False(File.Exists(GrantPath));
        Assert.False(File.Exists(OccurrenceGrantPath));
        Assert.False(File.Exists(OccurrenceClientPath));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData(GoogleCalendarGrant.MailSendScope, false, false)]
    [InlineData(GoogleCalendarGrant.MailModifyScope, false, false)]
    [InlineData(MailScopes, true, false)]
    [InlineData(ManagedMailScopes, true, true)]
    public async Task GmailIsOptionalAndNeedsBothScopes(string mail, bool connected, bool manage)
    {
        provider.Mail = mail;
        var state = await Begin();
        Assert.True(await session.Complete("browser", state, state, default));
        var status = await session.Get("csrf", default);
        Assert.True(status.Connected);
        Assert.Equal(connected, status.MailConnected);
        var grant = JsonSerializer.Deserialize<GoogleCalendarGrant>(await File.ReadAllTextAsync(GrantPath))!;
        Assert.Equal(connected, grant.AllowsMail);
        // Managing mail is a further optional choice. It never counts without reading and sending.
        Assert.Equal(manage, grant.AllowsMailModify);
        Assert.Equal(
            mail.Contains("gmail.modify"),
            grant.Scopes!.Contains(GoogleCalendarGrant.MailModifyScope)
        );
        Assert.Contains(GoogleCalendarGrant.TasksScope, grant.Scopes!);
        Assert.DoesNotContain("AllowsMail", await File.ReadAllTextAsync(GrantPath));
    }

    [Fact]
    public async Task VerifiedConnectionPersistsTheClientAndGrantPrivatelyUntilDisconnected()
    {
        var state = await Begin();
        Assert.False(File.Exists(ClientPath));
        await Denied(state, "other-browser");
        await Denied("wrong");
        Assert.Equal(0, provider.Exchanges);
        Assert.True(await session.Complete("browser", state, state, default));
        await Denied(state);
        Assert.Equal(1, provider.Exchanges);
        var status = await session.Get("csrf", default);
        Assert.True(status.Connected);
        Assert.True(status.Configured);
        Assert.Equal(Email, status.Email);
        if (!OperatingSystem.IsWindows())
        {
            foreach (var path in new[] { ClientPath, GrantPath })
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }
        }
        var text = await File.ReadAllTextAsync(GrantPath);
        Assert.DoesNotContain("fixture-secret", text);
        var grant = JsonSerializer.Deserialize<GoogleCalendarGrant>(text)!;
        Assert.Equal(Email, grant.Email);
        Assert.Equal("owner-id", grant.Subject);
        Assert.Equal("fixture-refresh", grant.RefreshToken);
        Assert.False(status.MailConnected);
        Assert.False(grant.AllowsMail);

        Assert.True(await session.Disconnect(default));
        Assert.False(File.Exists(GrantPath));
        var after = await session.Get("csrf", default);
        Assert.False(after.Connected);
        Assert.True(after.Configured);
        Assert.Null(after.Email);
        var reconnect = await Begin(new());
        Assert.True(await session.Complete("browser", reconnect, reconnect, default));
    }

    [Fact]
    public async Task ExpiredCancelledAndReplacedAttemptsCannotBeReused()
    {
        var expired = await Begin();
        clock.Advance(TimeSpan.FromMinutes(5));
        await Denied(expired);
        var replaced = await Begin();
        var cancelled = await Begin();
        await Denied(replaced);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete("browser", cancelled, "", default)
        );
        await Denied(cancelled);
        Assert.Equal(0, provider.Exchanges);
    }

    [Fact]
    public async Task DisconnectWinsOverAnInFlightExchange()
    {
        var state = await Begin();
        provider.BeforeResponse = async () =>
        {
            await session.Disconnect(default);
        };
        await Denied(state);
        Assert.Equal(1, provider.Exchanges);
        Assert.False(File.Exists(GrantPath));
        Assert.False(File.Exists(ClientPath));
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("presenter")]
    [InlineData("expired")]
    [InlineData("missing-subject")]
    [InlineData("nonce")]
    [InlineData("unverified")]
    [InlineData("other-email")]
    [InlineData("gmail-alias")]
    [InlineData("missing-refresh")]
    [InlineData("missing-scope")]
    [InlineData("provider-error")]
    public async Task InvalidIdentityOrIncompleteConsentNeverIssuesAGrant(string error)
    {
        provider.Error = error;
        var state = await Begin();
        await Denied(state);
        await Denied(state);
        Assert.Equal(1, provider.Exchanges);
        Assert.False(File.Exists(GrantPath));
        Assert.False(File.Exists(ClientPath));
    }

    [Fact]
    public async Task AChangedSubjectWithTheSameEmailCannotReplaceTheActiveGrant()
    {
        var first = await Begin();
        await session.Complete("browser", first, first, default);
        var saved = await File.ReadAllTextAsync(GrantPath);
        provider.Error = "subject-change";
        var second = await Begin(new());
        await Denied(second);
        Assert.Equal(saved, await File.ReadAllTextAsync(GrantPath));
    }

    [Fact]
    public async Task BrowserUsesOnlyCsrfAndShortLivedConsentCookies()
    {
        var start = Controller();
        var initial = await start.Session(default);
        Assert.False(initial.Connected);
        var result = await start.Google(request, default);
        var state = provider.Record(Assert.IsType<string>(result.Value), Local);
        var cookies = start.Response.Headers.SetCookie;
        Assert.Equal(2, cookies.Count);
        var anti = cookies.Single(value => value!.StartsWith(SessionCookies.Anti, StringComparison.Ordinal))!;
        Assert.Contains("samesite=strict", anti);
        var cookie = cookies.Single(value =>
            value!.StartsWith(SessionCookies.Google, StringComparison.Ordinal)
        )!;
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        var callback = Controller();
        callback.Request.Headers.Cookie = cookie.Split(';')[0];
        callback.Request.QueryString = new QueryString($"?code={state}&state={state}");
        Assert.Equal("/?google=connected", (await callback.Callback(default)).Url);
        Assert.Single(callback.Response.Headers.SetCookie);
        Assert.Contains(SessionCookies.Google, callback.Response.Headers.SetCookie.ToString());
        Assert.Equal("/?google=failed", (await callback.Callback(default)).Url);
        Assert.True(await callback.Disconnect(default));
    }

    private SessionController Controller()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(Local);
        return new SessionController(session)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
    }

    private async Task<string> Begin(GoogleClientRequestDto? client = null)
    {
        var url = await session.Begin(client ?? request, "browser", default);
        return provider.Record(url, Local, client?.TaskOccurrences == true);
    }

    private async Task InvalidOccurrenceClient(GoogleClientRequestDto client)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Begin(client, "browser", default)
        );
        Assert.Equal("google_occurrence_client_invalid", error.Message);
    }

    private async Task Denied(string state, string browser = "browser")
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete(browser, state, state, default)
        );
        Assert.Equal("google_consent_invalid", error.Message);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan elapsed) => now += elapsed;
    }

    private sealed class Provider : HttpMessageHandler
    {
        private readonly RSA key = RSA.Create(2048);
        private readonly Dictionary<
            string,
            (string Nonce, string Challenge, string Redirect, string ClientId)
        > pending = [];
        public string? Error { get; set; }
        public string Mail { get; set; } = "";
        public Func<Task>? BeforeResponse { get; set; }
        public int Exchanges { get; private set; }
        public int Refreshes { get; private set; }

        public string Record(string url, string host, bool occurrences = false)
        {
            Assert.DoesNotContain("fixture-secret", url);
            Assert.DoesNotContain(Email, url);
            var destination = new Uri(url);
            Assert.Equal(
                "https://accounts.google.com/o/oauth2/v2/auth",
                destination.GetLeftPart(UriPartial.Path)
            );
            var query = QueryHelpers.ParseQuery(destination.Query);
            var redirect = $"https://{host}{SessionCookies.Callback}";
            Assert.Equal(redirect, query["redirect_uri"].ToString());
            var client = occurrences ? OccurrenceClient : Client;
            Assert.Equal(client, query["client_id"].ToString());
            Assert.Equal("S256", query["code_challenge_method"].ToString());
            Assert.Equal("offline", query["access_type"].ToString());
            Assert.Equal(
                "openid email " + (occurrences ? OccurrenceScope : Scopes + " " + ManagedMailScopes),
                query["scope"].ToString()
            );
            var state = query["state"].ToString();
            Assert.Equal(64, state.Length);
            pending.Add(
                state,
                (query["nonce"].ToString(), query["code_challenge"].ToString(), redirect, client)
            );
            return state;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            if (request.Method == HttpMethod.Get)
            {
                Assert.Equal("https://www.googleapis.com/oauth2/v3/certs", request.RequestUri?.AbsoluteUri);
                var parameters = key.ExportParameters(false);
                return Reply(
                    new
                    {
                        keys = new[]
                        {
                            new
                            {
                                kty = "RSA",
                                kid = "fixture",
                                alg = "RS256",
                                e = Base64UrlEncoder.Encode(parameters.Exponent!),
                                n = Base64UrlEncoder.Encode(parameters.Modulus!),
                            },
                        },
                    }
                );
            }
            Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri?.AbsoluteUri);
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
            if (form["grant_type"] == "refresh_token")
            {
                Refreshes++;
                Assert.Equal(OccurrenceClient, form["client_id"].ToString());
                Assert.Equal("occurrence-fixture-secret", form["client_secret"].ToString());
                Assert.Equal("occurrence-fixture-refresh", form["refresh_token"].ToString());
                return Reply(
                    new
                    {
                        access_token = "occurrence-fixture-access",
                        token_type = "Bearer",
                        expires_in = 3600,
                    }
                );
            }
            Exchanges++;
            Assert.Equal("authorization_code", form["grant_type"].ToString());
            var expected = pending[form["code"].ToString()];
            var occurrences = expected.ClientId == OccurrenceClient;
            Assert.Equal(expected.ClientId, form["client_id"].ToString());
            Assert.Equal(
                occurrences ? "occurrence-fixture-secret" : "fixture-secret",
                form["client_secret"].ToString()
            );
            Assert.Equal(expected.Redirect, form["redirect_uri"].ToString());
            var verifier = Encoding.ASCII.GetBytes(form["code_verifier"].ToString());
            Assert.Equal(expected.Challenge, WebEncoders.Base64UrlEncode(SHA256.HashData(verifier)));
            if (BeforeResponse != null)
            {
                await BeforeResponse();
            }

            if (Error == "provider-error")
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }

            return Reply(
                new
                {
                    id_token = Sign(expected.Nonce, expected.ClientId),
                    refresh_token = Error == "missing-refresh" ? null
                    : occurrences ? "occurrence-fixture-refresh"
                    : "fixture-refresh",
                    token_type = "Bearer",
                    scope = Error switch
                    {
                        "missing-scope" => GoogleCalendarGrant.Scope,
                        "excess-scope" => OccurrenceScope + " " + GoogleCalendarGrant.TasksScope,
                        _ => occurrences
                            ? "openid https://www.googleapis.com/auth/userinfo.email " + OccurrenceScope
                            : (Scopes + " " + Mail).TrimEnd(),
                    },
                }
            );
        }

        private string Sign(string nonce, string client)
        {
            using var wrong = Error == "signature" ? RSA.Create(2048) : null;
            var claims = new Dictionary<string, object>
            {
                ["nonce"] = Error == "nonce" ? "other" : nonce,
                ["azp"] = Error == "presenter" ? "other" : client,
                ["email_verified"] = Error != "unverified",
                ["email"] = Error switch
                {
                    "other-email" => "other@example.test",
                    "gmail-alias" => Email.Replace("daybyday.", "daybyday", StringComparison.Ordinal),
                    _ => Email,
                },
            };
            if (Error != "missing-subject")
            {
                claims["sub"] = Error == "subject-change" ? "other-id" : "owner-id";
            }

            return new JsonWebTokenHandler().CreateToken(
                new SecurityTokenDescriptor
                {
                    Issuer = Error == "issuer" ? "https://wrong.example.test" : "https://accounts.google.com",
                    Audience = Error == "audience" ? "other" : client,
                    NotBefore = DateTime.UtcNow.AddMinutes(-5),
                    Expires = DateTime.UtcNow.AddMinutes(Error == "expired" ? -1 : 5),
                    Claims = claims,
                    SigningCredentials = new SigningCredentials(
                        new RsaSecurityKey(wrong ?? key) { KeyId = "fixture" },
                        SecurityAlgorithms.RsaSha256
                    ),
                }
            );
        }

        private static HttpResponseMessage Reply(object body) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                key.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    public void Dispose()
    {
        services.Dispose();
        Directory.Delete(folder, true);
    }
}
