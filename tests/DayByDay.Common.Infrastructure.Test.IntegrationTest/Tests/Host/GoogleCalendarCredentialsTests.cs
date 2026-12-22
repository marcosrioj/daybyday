using System.Net;
using System.Net.Http.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Access tokens come from the vault's refresh token and the host's client. Nothing is read from a file.
public sealed class GoogleCalendarCredentialsTests
{
    private const string Client = "fixture-2026.apps.googleusercontent.com";
    private const string Email = "daybyday.test.fixture@gmail.com";
    private static readonly Guid Member = Guid.Parse("6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22");

    private static async Task<MemoryVault> Saved(params Guid[] users)
    {
        var vault = new MemoryVault();
        foreach (var user in users)
        {
            await vault.Save(
                user,
                new GoogleCalendarGrant
                {
                    Email = Email,
                    ClientId = Client,
                    Subject = "owner-id",
                    RefreshToken = "fixture-refresh",
                },
                default
            );
        }
        return vault;
    }

    private static GoogleClients Clients(string client = Client) => new(Email, client, "fixture-secret");

    private sealed class Owner(Guid id) : ICurrentUser
    {
        public Guid UserId => id;
    }

    [Fact]
    public async Task ConcurrentReadsRefreshOnceAndRemovingTheGrantStopsAccess()
    {
        var vault = await Saved(OwnerUser.OwnerId);
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var tokens = new GoogleAccessTokens(
            vault,
            Clients(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        var credentials = new UserCalendarCredentials(new Owner(OwnerUser.OwnerId), tokens);
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => credentials.GetAccessToken(default).AsTask())
        );
        Assert.All(results, token => Assert.Equal("fixture-access", token));
        Assert.Equal(1, handler.Requests);
        await vault.Remove(OwnerUser.OwnerId, default);
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task EachUserHasTheirOwnTokenAndNeverAnotherUsers()
    {
        var vault = await Saved(OwnerUser.OwnerId);
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var tokens = new GoogleAccessTokens(
            vault,
            Clients(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        Assert.Equal(
            "fixture-access",
            await new UserCalendarCredentials(new Owner(OwnerUser.OwnerId), tokens).GetAccessToken(default)
        );
        // A member with no grant never receives the owner's token.
        Assert.Null(await new UserCalendarCredentials(new Owner(Member), tokens).GetAccessToken(default));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task ChangingTheConfiguredClientDisablesCachedTokens()
    {
        var vault = await Saved(OwnerUser.OwnerId);
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var first = new GoogleAccessTokens(
            vault,
            Clients(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        Assert.Equal("fixture-access", await first.GetAccessToken(OwnerUser.OwnerId, default));
        // A grant given to another client is not this installation's. The user connects again.
        using var other = new GoogleAccessTokens(
            vault,
            Clients("other-2026.apps.googleusercontent.com"),
            TimeProvider.System,
            new HttpClient(handler)
        );
        Assert.Null(await other.GetAccessToken(OwnerUser.OwnerId, default));
        // Without a client in the environment there is no access at all.
        using var none = new GoogleAccessTokens(
            vault,
            new GoogleClients(null, null, null),
            TimeProvider.System,
            new HttpClient(handler)
        );
        Assert.Null(await none.GetAccessToken(OwnerUser.OwnerId, default));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task InvalidGrantsAskTheUserToReconnectWithoutExposingCredentials()
    {
        var vault = await Saved(OwnerUser.OwnerId);
        var handler = new TokenHandler(HttpStatusCode.BadRequest);
        using var tokens = new GoogleAccessTokens(
            vault,
            Clients(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tokens.GetAccessToken(OwnerUser.OwnerId, default).AsTask()
        );
        Assert.Equal("google_reconnect", error.Message);
        Assert.DoesNotContain("fixture-refresh", error.Message);
        Assert.Equal(1, handler.Requests);
    }

    private sealed class TokenHandler(HttpStatusCode status) : HttpMessageHandler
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
