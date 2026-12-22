using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// The Google client comes from the host's environment and every grant is kept in the vault, so nothing here touches a
// file. The provider is a fixture and no request leaves the machine.
public sealed class GoogleConnectionTests : IDisposable
{
    internal const string Client = "fixture-2026.apps.googleusercontent.com";
    private const string OccurrenceClient = "fixture-occurrences.apps.googleusercontent.com";
    private const string OccurrenceScope = "https://www.googleapis.com/auth/tasks.readonly";
    internal const string Email = "daybyday.test.fixture@gmail.com";
    private const string Scopes = GoogleCalendarGrant.Scope + " " + GoogleCalendarGrant.TasksScope;
    private const string MailScopes =
        GoogleCalendarGrant.MailSendScope + " " + GoogleCalendarGrant.MailReadScope;
    internal const string ManagedMailScopes = MailScopes + " " + GoogleCalendarGrant.MailModifyScope;
    private const string Local = "https://localhost:7443";
    private const string Remote = "https://web.example.test";
    private const string Today = "/#/today";
    private const string Connected = "/?google=connected";
    private readonly Clock clock = new();
    private readonly Provider provider = new();
    private readonly MemoryVault vault = new();
    private readonly FakeDirectory directory = new();
    private readonly GoogleClients clients = new(
        Email,
        Client,
        "fixture-secret",
        OccurrenceClient,
        "occurrence-fixture-secret"
    );
    private readonly ServiceProvider services;
    private readonly ISessionService session;
    private readonly GoogleConnectRequestDto occurrences = new() { TaskOccurrences = true };

    public GoogleConnectionTests()
    {
        services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IGoogleGrantVault>(vault)
            .AddSingleton<IGoogleConnection>(_ => new GoogleConnection(
                clients,
                clock,
                new HttpClient(provider),
                directory,
                vault
            ))
            .AddSessionBusiness()
            .BuildServiceProvider();
        session = services.GetRequiredService<ISessionService>();
    }

    private GoogleCalendarGrant? Grant => vault.Peek(OwnerUser.OwnerId);

    [Fact]
    public async Task WithoutAHostClientTheInstallationIsNotConfiguredAndNothingStarts()
    {
        using var bare = new GoogleConnection(
            new GoogleClients(null, null, null),
            clock,
            new HttpClient(provider, disposeHandler: false),
            directory,
            vault
        );
        Assert.False(bare.Status("token", false).Configured);
        foreach (var purpose in new[] { GooglePurpose.Login, GooglePurpose.Integration })
        {
            var error = Assert.Throws<ApiErrorException>(() =>
                bare.Begin(new(), "browser", Local, purpose, null)
            );
            Assert.Equal("google_setup_invalid", error.Message);
        }
        Assert.Equal(
            "google_occurrence_client_invalid",
            Assert
                .Throws<ApiErrorException>(() =>
                    bare.Begin(occurrences, "browser", Local, GooglePurpose.Integration, null)
                )
                .Message
        );
        Assert.Equal(0, provider.Exchanges);
        // A client that is not a Web client of Google, or an owner that is not a Gmail address, is no client.
        Assert.Null(new GoogleClients(Email, "other-client", "secret").Standard);
        Assert.Null(new GoogleClients("owner@example.test", Client, "secret").Standard);
        Assert.Null(new GoogleClients(Email, Client, "secret with spaces").Standard);
        Assert.Null(new GoogleClients(Email, Client, "secret", Client, "secret").Schedule);
    }

    [Fact]
    public async Task ConnectingNeedsTheOwnerToHaveSignedInWithTheSameGoogleAccount()
    {
        var before = await session.Get("token", null, default);
        Assert.True(before.Configured);
        Assert.False(before.Connected);
        Assert.False(before.OccurrencesConfigured);
        Assert.Null(before.Email);
        // Nobody has signed in, so no Google account is pinned and the grant is refused.
        await Denied(await Begin());
        Assert.Null(Grant);
        await SignInOwner();
        provider.Error = "subject-change";
        await Denied(await Begin());
        Assert.Null(Grant);
    }

    private async Task SignInOwner()
    {
        var state = await Login();
        Assert.Equal(Today, await session.Complete("browser", Local, state, state, default));
        Assert.Equal(OwnerUser.OwnerId, session.SignedInUserId);
    }

    [Fact]
    public async Task OccurrencesRequireASeparateReadOnlyConsentAndDisconnectRemovesBothGrants()
    {
        await SignInOwner();
        await InvalidOccurrenceClient();
        var first = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, first, first, default));
        var primary = Grant!;
        var state = await Begin(occurrences);
        await Denied(state, "other-browser");
        Assert.Equal(Connected, await session.Complete("browser", Local, state, state, default));
        await Denied(state);
        Assert.Equal(3, provider.Exchanges);
        var status = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.True(status.Connected);
        Assert.True(status.OccurrencesConfigured);
        Assert.True(status.OccurrencesConnected);
        Assert.Equal(Email, status.Email);
        var grant = Grant!;
        Assert.Equal(primary.RefreshToken, grant.RefreshToken);
        Assert.Equal(primary.Scopes, grant.Scopes);
        Assert.Equal(new GoogleScheduleGrant(OccurrenceClient, "occurrence-fixture-refresh"), grant.Schedule);
        // Connecting Google again keeps the schedule grant, and the secret is never part of a grant.
        var reconnect = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, reconnect, reconnect, default));
        Assert.Equal(grant.Schedule, Grant!.Schedule);
        Assert.DoesNotContain("fixture-secret", System.Text.Json.JsonSerializer.Serialize(Grant));
        Assert.True(await session.Disconnect(default));
        Assert.Null(Grant);
        var after = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.False(after.Connected);
        Assert.False(after.OccurrencesConnected);
        Assert.True(after.OccurrencesConfigured);
        await InvalidOccurrenceClient();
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
        await SignInOwner();
        var first = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, first, first, default));
        var grant = System.Text.Json.JsonSerializer.Serialize(Grant);
        provider.Error = error;
        await Denied(await Begin(occurrences));
        Assert.Equal(grant, System.Text.Json.JsonSerializer.Serialize(Grant));
        var status = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.True(status.Connected);
        Assert.False(status.OccurrencesConnected);
    }

    [Fact]
    public async Task OccurrenceCredentialsNeverUseThePrimaryTokenAndRecheckThePrimaryGrant()
    {
        await SignInOwner();
        var first = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, first, first, default));
        using var tokens = new GoogleAccessTokens(
            vault,
            clients,
            clock,
            new HttpClient(provider, disposeHandler: false)
        );
        var credentials = new GoogleOccurrenceCredentials(tokens);
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(0, provider.Refreshes);
        var extra = await Begin(occurrences);
        Assert.Equal(Connected, await session.Complete("browser", Local, extra, extra, default));
        Assert.Equal("occurrence-fixture-access", await credentials.GetAccessToken(default));
        Assert.Equal("occurrence-fixture-access", await credentials.GetAccessToken(default));
        Assert.Equal(1, provider.Refreshes);
        await vault.Remove(OwnerUser.OwnerId, default);
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(1, provider.Refreshes);
    }

    [Fact]
    public async Task DisconnectDuringOccurrenceConsentCannotResurrectAccess()
    {
        await SignInOwner();
        var first = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, first, first, default));
        var extra = await Begin(occurrences);
        provider.BeforeResponse = async () =>
        {
            await session.Disconnect(default);
        };
        await Denied(extra);
        Assert.Null(Grant);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData(GoogleCalendarGrant.MailSendScope, false, false)]
    [InlineData(GoogleCalendarGrant.MailModifyScope, false, false)]
    [InlineData(MailScopes, true, false)]
    [InlineData(ManagedMailScopes, true, true)]
    public async Task GmailIsOptionalAndNeedsBothScopes(string mail, bool connected, bool manage)
    {
        await SignInOwner();
        provider.Mail = mail;
        var state = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, state, state, default));
        var status = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.True(status.Connected);
        Assert.Equal(connected, status.MailConnected);
        var grant = Grant!;
        Assert.Equal(connected, grant.AllowsMail);
        // Managing mail is a further optional choice. It never counts without reading and sending.
        Assert.Equal(manage, grant.AllowsMailModify);
        Assert.Equal(
            mail.Contains("gmail.modify"),
            grant.Scopes!.Contains(GoogleCalendarGrant.MailModifyScope)
        );
        Assert.Contains(GoogleCalendarGrant.TasksScope, grant.Scopes!);
    }

    [Fact]
    public async Task VerifiedConnectionKeepsTheGrantOnlyInTheVaultUntilDisconnected()
    {
        await SignInOwner();
        var state = await Begin();
        Assert.Null(Grant);
        await Denied(state, "other-browser");
        await Denied("wrong");
        Assert.Equal(1, provider.Exchanges);
        Assert.Equal(Connected, await session.Complete("browser", Local, state, state, default));
        await Denied(state);
        Assert.Equal(2, provider.Exchanges);
        var status = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.True(status.Connected);
        Assert.True(status.Configured);
        Assert.Equal(Email, status.Email);
        var grant = Grant!;
        Assert.Equal(Email, grant.Email);
        Assert.Equal("owner-id", grant.Subject);
        Assert.Equal(Client, grant.ClientId);
        Assert.Equal("fixture-refresh", grant.RefreshToken);
        Assert.False(status.MailConnected);
        Assert.False(grant.AllowsMail);

        Assert.True(await session.Disconnect(default));
        Assert.Null(Grant);
        var after = await session.Get("csrf", clock.GetUtcNow().AddDays(1), default);
        Assert.False(after.Connected);
        Assert.True(after.Configured);
        Assert.Null(after.Email);
        var reconnect = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, reconnect, reconnect, default));
    }

    [Fact]
    public async Task ExpiryAndCancellationAffectOnlyTheIndividualAttempt()
    {
        await SignInOwner();
        var expired = await Begin();
        clock.Advance(TimeSpan.FromMinutes(5));
        await Denied(expired);
        var independent = await Begin();
        var cancelled = await Begin();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete("browser", Local, cancelled, "", default)
        );
        await Denied(cancelled);
        Assert.Equal(1, provider.Exchanges);
        Assert.Equal(Connected, await session.Complete("browser", Local, independent, independent, default));
    }

    [Fact]
    public async Task DisconnectWinsOverAnInFlightExchange()
    {
        await SignInOwner();
        var state = await Begin();
        provider.BeforeResponse = async () =>
        {
            await session.Disconnect(default);
        };
        await Denied(state);
        Assert.Equal(2, provider.Exchanges);
        Assert.Null(Grant);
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
        await SignInOwner();
        provider.Error = error;
        var state = await Begin();
        await Denied(state);
        await Denied(state);
        Assert.Equal(2, provider.Exchanges);
        Assert.Null(Grant);
    }

    [Fact]
    public async Task AChangedSubjectWithTheSameEmailCannotReplaceTheActiveGrant()
    {
        await SignInOwner();
        var first = await Begin();
        await session.Complete("browser", Local, first, first, default);
        var saved = System.Text.Json.JsonSerializer.Serialize(Grant);
        provider.Error = "subject-change";
        await Denied(await Begin());
        Assert.Equal(saved, System.Text.Json.JsonSerializer.Serialize(Grant));
    }

    private async Task<string> Login(string origin = Local, string? returnTo = null)
    {
        var url = await session.Begin(new(), "browser", origin, GooglePurpose.Login, returnTo, default);
        Assert.DoesNotContain("questions", url);
        return provider.Record(url, origin, login: true);
    }

    [Fact]
    public async Task ASignInChecksTheExactOrigin()
    {
        var remote = provider.Record(
            await session.Begin(new(), "second", Remote, GooglePurpose.Login, null, default),
            Remote,
            login: true
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete("second", Local, remote, remote, default)
        );
        Assert.Equal(0, provider.Exchanges);
        Assert.Equal(Today, await session.Complete("second", Remote, remote, remote, default));
        Assert.Null(Grant);
        var status = await session.Get("token", null, default);
        Assert.True(status.Configured);
        Assert.False(status.Connected);
        Assert.False(status.Authenticated);
        Assert.Null(status.Email);
    }

    [Fact]
    public async Task LoginDoesNotRequireOrReplaceAnyGrantAndRemainsBoundAfterDisconnect()
    {
        await SignInOwner();
        var first = await Begin();
        Assert.Equal(Connected, await session.Complete("browser", Local, first, first, default));
        var saved = System.Text.Json.JsonSerializer.Serialize(Grant);
        const string destination = "/#/questions/42";
        var state = await Login(Remote, destination);
        await Denied(state);
        provider.Error = "missing-refresh";
        Assert.Equal(destination, await session.Complete("browser", Remote, state, state, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete("browser", Remote, state, state, default)
        );
        Assert.Equal(saved, System.Text.Json.JsonSerializer.Serialize(Grant));
        Assert.True(await session.Disconnect(default));
        Assert.Null(Grant);
        var again = await Login();
        Assert.Equal(Today, await session.Complete("browser", Local, again, again, default));
        Assert.Null(Grant);
        // The Google account that signed the owner in first stays the owner's. Another one cannot take over.
        provider.Error = "subject-change";
        await Denied(await Login());
        await Denied(await Begin());
        Assert.Null(Grant);
    }

    [Fact]
    public async Task AnExpiredRefreshTokenDoesNotBlockLogin()
    {
        await SignInOwner();
        var first = await Begin();
        await session.Complete("browser", Local, first, first, default);
        var saved = System.Text.Json.JsonSerializer.Serialize(Grant);
        using var tokens = new GoogleAccessTokens(
            vault,
            clients,
            clock,
            new HttpClient(provider, disposeHandler: false)
        );
        provider.Error = "expired-grant";
        var expired = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tokens.GetAccessToken(OwnerUser.OwnerId, default).AsTask()
        );
        Assert.Equal("google_reconnect", expired.Message);
        provider.Error = null;
        var state = await Login();
        Assert.Equal(Today, await session.Complete("browser", Local, state, state, default));
        Assert.Equal(1, provider.Refreshes);
        Assert.Equal(saved, System.Text.Json.JsonSerializer.Serialize(Grant));
    }

    [Fact]
    public async Task ConcurrentLoginAttemptsAreIndependentOfIntegrationDisconnect()
    {
        await SignInOwner();
        var first = await Begin();
        await session.Complete("browser", Local, first, first, default);
        var a = await Login(Local);
        var b = await Login(Remote);
        await session.Disconnect(default);
        Assert.Equal(Today, await session.Complete("browser", Remote, b, b, default));
        Assert.Equal(Today, await session.Complete("browser", Local, a, a, default));
        Assert.Null(Grant);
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
    public async Task NoExistingGrantCanSubstituteForAnOwnerIdToken(string error)
    {
        await SignInOwner();
        var first = await Begin();
        await session.Complete("browser", Local, first, first, default);
        provider.Error = error;
        var state = await Login();
        await Denied(state);
        await Denied(state);
        Assert.Equal(3, provider.Exchanges);
    }

    [Theory]
    [InlineData("https://example.test/")]
    [InlineData("//example.test/")]
    [InlineData("/api/session")]
    [InlineData("/#//example.test")]
    [InlineData("/#/today\escape")]
    [InlineData("/#/today\r\nLocation: https://example.test/")]
    [InlineData("/#/today%0D%0A")]
    [InlineData("/#/not-a-page")]
    public async Task LoginRejectsUnsafeReturnDestinations(string destination)
    {
        await Assert.ThrowsAsync<ApiErrorException>(() => Login(Local, destination));
    }

    [Fact]
    public async Task AScheduleConsentCannotBeStartedWithoutAGrantOrAsASignIn()
    {
        var login = Assert.Throws<ApiErrorException>(() =>
            services
                .GetRequiredService<IGoogleConnection>()
                .Begin(occurrences, "browser", Local, GooglePurpose.Login, null)
        );
        Assert.Equal("google_setup_invalid", login.Message);
        // The schedule consent adds to the owner's own Google grant, so it has to exist first.
        await SignInOwner();
        await InvalidOccurrenceClient();
        Assert.Equal(1, provider.Exchanges);
    }

    [Fact]
    public void OnlyTheOwnerMayGiveTheScheduleConsentAndAMemberOnlyConnectsTheirOwnGrant()
    {
        var google = services.GetRequiredService<IGoogleConnection>();
        var member = Guid.NewGuid();
        Assert.Equal(
            "owner_only",
            Assert
                .Throws<ApiErrorException>(() =>
                    google.Begin(occurrences, "browser", Local, GooglePurpose.Integration, null, member)
                )
                .Message
        );
        var url = google.Begin(new(), "browser", Local, GooglePurpose.Integration, null, member);
        Assert.StartsWith("https://accounts.google.com/", url);
    }

    private async Task<string> Begin(GoogleConnectRequestDto? request = null)
    {
        var url = await session.Begin(
            request ?? new(),
            "browser",
            Local,
            GooglePurpose.Integration,
            null,
            default
        );
        return provider.Record(url, Local, request?.TaskOccurrences == true);
    }

    private async Task InvalidOccurrenceClient()
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Begin(occurrences, "browser", Local, GooglePurpose.Integration, null, default)
        );
        Assert.Equal("google_occurrence_client_invalid", error.Message);
    }

    private async Task Denied(string state, string browser = "browser")
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Complete(browser, Local, state, state, default)
        );
        Assert.Equal("google_consent_invalid", error.Message);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan elapsed) => now += elapsed;
    }

    internal sealed class Provider : HttpMessageHandler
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
        public string? PersonEmail { get; set; }
        public string? PersonSubject { get; set; }

        public string Record(string url, string origin, bool occurrences = false, bool login = false)
        {
            Assert.DoesNotContain("fixture-secret", url);
            Assert.DoesNotContain(Email, url);
            var destination = new Uri(url);
            Assert.Equal(
                "https://accounts.google.com/o/oauth2/v2/auth",
                destination.GetLeftPart(UriPartial.Path)
            );
            var query = QueryHelpers.ParseQuery(destination.Query);
            var redirect = origin + SessionCookies.Callback;
            Assert.Equal(redirect, query["redirect_uri"].ToString());
            var client = occurrences ? OccurrenceClient : Client;
            Assert.Equal(client, query["client_id"].ToString());
            Assert.Equal("S256", query["code_challenge_method"].ToString());
            if (login)
            {
                Assert.Equal("openid email", query["scope"].ToString());
                Assert.False(query.ContainsKey("access_type"));
                Assert.False(query.ContainsKey("prompt"));
            }
            else
            {
                Assert.Equal("offline", query["access_type"].ToString());
                Assert.Equal(
                    "openid email " + (occurrences ? OccurrenceScope : Scopes + " " + ManagedMailScopes),
                    query["scope"].ToString()
                );
            }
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
                if (Error == "expired-grant")
                {
                    Assert.Equal(Client, form["client_id"].ToString());
                    return new HttpResponseMessage(HttpStatusCode.BadRequest);
                }
                if (form["refresh_token"] == "fixture-refresh")
                {
                    Assert.Equal(Client, form["client_id"].ToString());
                    Assert.Equal("fixture-secret", form["client_secret"].ToString());
                    return Reply(
                        new
                        {
                            access_token = "fixture-access",
                            token_type = "Bearer",
                            expires_in = 3600,
                        }
                    );
                }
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
                    _ => PersonEmail ?? Email,
                },
            };
            if (Error != "missing-subject")
            {
                claims["sub"] = Error == "subject-change" ? "other-id" : PersonSubject ?? "owner-id";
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

    public void Dispose() => services.Dispose();
}
