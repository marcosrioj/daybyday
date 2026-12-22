using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Google;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Google's sign-in and token endpoints as the host sees them, for one synthetic person at a time.
internal sealed class GoogleFixture : HttpMessageHandler
{
    internal const string Client = "fixture-2026.apps.googleusercontent.com";
    internal const string Secret = "fixture-secret";
    internal const string Email = "daybyday.test.fixture@gmail.com";
    internal const string Subject = "person-id";
    private const string Auth = "https://www.googleapis.com/auth/";
    internal const string EventsScope = Auth + "calendar.events.owned";
    internal const string TasksScope = Auth + "tasks";
    internal const string SendScope = Auth + "gmail.send";
    internal const string ReadScope = Auth + "gmail.readonly";
    internal const string ModifyScope = Auth + "gmail.modify";
    internal const string MailScopes = SendScope + " " + ReadScope;
    internal const string ManagedMailScopes = MailScopes + " " + ModifyScope;

    private readonly RSA key = RSA.Create(2048);
    private readonly Dictionary<string, (string Nonce, string Challenge, string Redirect)> pending = [];
    public string? Error { get; set; }
    public string Mail { get; set; } = "";
    public Func<Task>? BeforeResponse { get; set; }
    public int Exchanges { get; private set; }
    public int Refreshes { get; private set; }
    public string PersonEmail { get; set; } = Email;
    public string PersonSubject { get; set; } = Subject;

    // The account provider of the host over this fixture. Nothing leaves the machine.
    public GoogleAccount Account(TimeProvider? clock = null) =>
        new(new GoogleClient(Client, Secret), clock ?? TimeProvider.System, new HttpClient(this, false));

    public string Record(string url, string origin, bool login = false)
    {
        Assert.DoesNotContain(Secret, url);
        Assert.DoesNotContain(Email, url);
        var destination = new Uri(url);
        Assert.Equal(
            "https://accounts.google.com/o/oauth2/v2/auth",
            destination.GetLeftPart(UriPartial.Path)
        );
        var query = QueryHelpers.ParseQuery(destination.Query);
        var redirect = origin + SessionCookies.CallbackPath("google");
        Assert.Equal(redirect, query["redirect_uri"].ToString());
        Assert.Equal(Client, query["client_id"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        if (login)
        {
            Assert.Equal("openid email", query["scope"].ToString());
            Assert.False(query.ContainsKey("access_type"));
            Assert.Equal("select_account", query["prompt"].ToString());
        }
        else
        {
            Assert.Equal("offline", query["access_type"].ToString());
            Assert.Equal("consent select_account", query["prompt"].ToString());
            Assert.Equal(
                $"openid email {EventsScope} {TasksScope} {ManagedMailScopes}",
                query["scope"].ToString()
            );
        }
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
        Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri?.AbsoluteUri);
        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
        if (form["grant_type"] == "refresh_token")
        {
            Refreshes++;
            if (Error == "expired-grant")
            {
                Assert.Equal(Client, form["client_id"].ToString());
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }
            Assert.Equal(Client, form["client_id"].ToString());
            Assert.Equal(Secret, form["client_secret"].ToString());
            Assert.Equal("fixture-refresh", form["refresh_token"].ToString());
            return Reply(
                new
                {
                    access_token = "fixture-access",
                    token_type = "Bearer",
                    expires_in = 3600,
                }
            );
        }
        Exchanges++;
        Assert.Equal("authorization_code", form["grant_type"].ToString());
        var expected = pending[form["code"].ToString()];
        Assert.Equal(Client, form["client_id"].ToString());
        Assert.Equal(Secret, form["client_secret"].ToString());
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
                scope = Error == "missing-scope"
                    ? EventsScope
                    : $"{EventsScope} {TasksScope} {Mail}".TrimEnd(),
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
            ["email"] = PersonEmail,
        };
        if (Error != "missing-subject")
        {
            claims["sub"] = PersonSubject;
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

internal static class GoogleFixtureHost
{
    // Puts the fixture in place of the host's own Google provider.
    public static IServiceCollection AddGoogle(
        this IServiceCollection services,
        GoogleFixture google,
        TimeProvider? clock = null
    ) => services.RemoveAll<IAccountProvider>().AddSingleton<IAccountProvider>(google.Account(clock));
}
