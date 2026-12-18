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
    private const string Email = "daybyday.test.fixture@gmail.com";
    private const string Scopes = GoogleCalendarGrant.Scope + " " + GoogleCalendarGrant.TasksScope;
    private const string Local = "localhost:7443";
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly Clock clock = new();
    private readonly Provider provider = new();
    private readonly ServiceProvider services;
    private readonly ISessionService session;
    private readonly GoogleClientRequestDto request = new()
    {
        ClientId = Client,
        ClientSecret = "fixture-secret",
    };
    private string GrantPath => Path.Combine(folder, GoogleCalendarGrant.FileName);
    private string ClientPath => Path.Combine(folder, "google-client.json");

    public GoogleConnectionTests()
    {
        File.WriteAllText(Path.Combine(folder, "owner-email"), Email);
        var grants = new GoogleGrantStore(new Machine(folder), folder);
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
        Assert.Null(before.Email);
        Assert.Equal("token", before.Csrf);
        await Assert.ThrowsAsync<ApiErrorException>(() => session.Begin(new(), "browser", default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Begin(new GoogleClientRequestDto { ClientId = Client }, "browser", default)
        );
        Assert.Equal(0, provider.Exchanges);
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
        return provider.Record(url, Local);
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
        private readonly Dictionary<string, (string Nonce, string Challenge, string Redirect)> pending = [];
        public string? Error { get; set; }
        public Func<Task>? BeforeResponse { get; set; }
        public int Exchanges { get; private set; }

        public string Record(string url, string host)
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
            Assert.Equal(Client, query["client_id"].ToString());
            Assert.Equal("S256", query["code_challenge_method"].ToString());
            Assert.Equal("offline", query["access_type"].ToString());
            Assert.Equal("openid email " + Scopes, query["scope"].ToString());
            var state = query["state"].ToString();
            Assert.Equal(64, state.Length);
            pending.Add(state, (query["nonce"].ToString(), query["code_challenge"].ToString(), redirect));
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
            Exchanges++;
            Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri?.AbsoluteUri);
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal("authorization_code", form["grant_type"].ToString());
            Assert.Equal("fixture-secret", form["client_secret"].ToString());
            var expected = pending[form["code"].ToString()];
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
                    id_token = Sign(expected.Nonce),
                    refresh_token = Error == "missing-refresh" ? null : "fixture-refresh",
                    token_type = "Bearer",
                    scope = Error == "missing-scope" ? GoogleCalendarGrant.Scope : Scopes,
                }
            );
        }

        private string Sign(string nonce)
        {
            using var wrong = Error == "signature" ? RSA.Create(2048) : null;
            var claims = new Dictionary<string, object>
            {
                ["nonce"] = Error == "nonce" ? "other" : nonce,
                ["azp"] = Error == "presenter" ? "other" : Client,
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
                    Audience = Error == "audience" ? "other" : Client,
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
