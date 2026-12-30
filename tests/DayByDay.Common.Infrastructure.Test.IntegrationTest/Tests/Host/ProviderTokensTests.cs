using System.Net;
using System.Net.Http.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Google;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Access tokens come from the refresh token in the vault and the host's client.
public sealed class ProviderTokensTests
{
    private static readonly Guid Someone = Guid.NewGuid();

    private static async Task<MemoryVault> Saved(params string[] capabilities)
    {
        var vault = new MemoryVault();
        await vault.Save(
            Someone,
            new(
                "google",
                GoogleFixture.Subject,
                GoogleFixture.Email,
                GoogleFixture.Client,
                "fixture-refresh",
                capabilities
            ),
            default
        );
        return vault;
    }

    private static ProviderTokens Tokens(
        MemoryVault vault,
        TokenHandler handler,
        string? client = GoogleFixture.Client,
        TimeProvider? clock = null
    ) =>
        new(
            vault,
            new([
                new GoogleAccount(
                    client == null ? null : new(client, "fixture-secret"),
                    clock ?? TimeProvider.System,
                    new HttpClient(handler, false)
                ),
            ]),
            clock ?? TimeProvider.System
        );

    [Fact]
    public async Task ConcurrentReadsRefreshOnceAndRemovingTheAccountStopsAccess()
    {
        var vault = await Saved();
        var handler = new TokenHandler();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var tokens = Tokens(vault, handler, clock: clock);
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => tokens.Get(Someone, "google", default).AsTask())
        );
        Assert.All(results, token => Assert.Equal("fixture-access", token));
        Assert.Equal(1, handler.Requests);

        // A token is replaced shortly before it runs out.
        clock.Advance(TimeSpan.FromMinutes(59));
        await tokens.Get(Someone, "google", default);
        Assert.Equal(2, handler.Requests);

        await vault.Remove(Someone, "google", default);
        Assert.Null(await tokens.Get(Someone, "google", default));
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task EachUserHasTheirOwnAccessAndOnlyForWhatTheyAllowed()
    {
        var handler = new TokenHandler();
        foreach (
            var (allowed, planning, mail, manage) in new (string[], bool, bool, bool)[]
            {
                ([], false, false, false),
                ([Capabilities.Tasks], false, false, false),
                ([Capabilities.Tasks, Capabilities.Calendar], true, false, false),
                ([Capabilities.Mail], false, true, false),
                ([Capabilities.Mail, Capabilities.MailManage], false, true, true),
            }
        )
        {
            var vault = await Saved(allowed);
            var tokens = Tokens(vault, handler);
            var mine = new UserCredentials(new TestUser(Someone), vault, tokens);
            Assert.Equal(
                planning ? GoogleFixture.Subject : null,
                ((IPlanningCredentials)mine).Account("google")
            );
            Assert.Equal(
                mail ? new EmailAccount(GoogleFixture.Email, manage) : null,
                ((IEmailCredentials)mine).Account("google")
            );
            Assert.Null(((IPlanningCredentials)mine).Account("other"));

            // Another user has connected nothing, and never borrows this account.
            var theirs = new UserCredentials(new TestUser(Guid.NewGuid()), vault, tokens);
            Assert.Null(((IPlanningCredentials)theirs).Account("google"));
            Assert.Null(((IEmailCredentials)theirs).Account("google"));
            Assert.Null(await theirs.GetAccessToken("google", default));
        }
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task AGrantOfAnotherClientOrAHostWithoutAClientGivesNoAccess()
    {
        var vault = await Saved();
        var handler = new TokenHandler();
        var other = Tokens(vault, handler, "other-2026.apps.googleusercontent.com");
        Assert.Null(await other.Get(Someone, "google", default));
        Assert.Null(await Tokens(vault, handler, null).Get(Someone, "google", default));
        Assert.Equal(0, handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "provider_reconnect")]
    [InlineData(HttpStatusCode.Unauthorized, "provider_reconnect")]
    [InlineData(HttpStatusCode.InternalServerError, "provider_unavailable")]
    public async Task ARefusedRefreshSaysWhatToDoWithoutExposingCredentials(
        HttpStatusCode status,
        string code
    )
    {
        var handler = new TokenHandler(status);
        var error = await Assert.ThrowsAsync<ApiErrorException>(async () =>
            await Tokens(await Saved(), handler).Get(Someone, "google", default)
        );
        Assert.Equal(code, error.Message);
        Assert.DoesNotContain("fixture-refresh", error.ToString());
        Assert.Equal(1, handler.Requests);
    }

    private sealed class TokenHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Requests++;
            Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri?.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            var form = await request.Content!.ReadAsStringAsync(ct);
            Assert.Contains("grant_type=refresh_token", form);
            Assert.Contains("refresh_token=fixture-refresh", form);
            Assert.Contains("client_secret=fixture-secret", form);
            await Task.Yield();
            return new HttpResponseMessage(status)
            {
                Content = JsonContent.Create(
                    new
                    {
                        access_token = "fixture-access",
                        expires_in = 3600,
                        token_type = "Bearer",
                    }
                ),
            };
        }
    }
}
