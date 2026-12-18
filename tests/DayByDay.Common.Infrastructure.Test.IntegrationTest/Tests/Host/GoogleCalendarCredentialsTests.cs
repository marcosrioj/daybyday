using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class GoogleCalendarCredentialsTests : IDisposable
{
    private const string Client = "fixture-2026.apps.googleusercontent.com";
    private const string Email = "daybyday.test.fixture@gmail.com";
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private string Link => Path.Combine(folder, GoogleCalendarGrant.FileName);

    private GoogleGrantStore SaveGrant()
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        File.WriteAllText(Path.Combine(folder, "owner-email"), Email);
        File.WriteAllText(
            Path.Combine(folder, "google-client.json"),
            JsonSerializer.Serialize(
                new { web = new { client_id = Client, client_secret = "fixture-secret" } }
            )
        );
        File.SetUnixFileMode(
            Path.Combine(folder, "google-client.json"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite
        );
        var grant = new GoogleCalendarGrant
        {
            Email = Email,
            ClientId = Client,
            Subject = "owner-id",
            RefreshToken = "fixture-refresh",
        };
        File.WriteAllText(Link, JsonSerializer.Serialize(grant));
        File.SetUnixFileMode(Link, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return new GoogleGrantStore(new Machine(folder), folder);
    }

    [Fact]
    public async Task ConcurrentReadsRefreshOnceAndRemovingTheGrantStopsAccess()
    {
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var credentials = new GoogleCalendarCredentials(
            SaveGrant(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => credentials.GetAccessToken(default).AsTask())
        );
        Assert.All(results, token => Assert.Equal("fixture-access", token));
        Assert.Equal(1, handler.Requests);
        File.Delete(Link);
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task ChangingTheConfiguredOwnerDisablesCachedTokens()
    {
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var credentials = new GoogleCalendarCredentials(
            SaveGrant(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        Assert.Equal("fixture-access", await credentials.GetAccessToken(default));
        File.WriteAllText(Path.Combine(folder, "owner-email"), "other.fixture@gmail.com");
        Assert.Null(await credentials.GetAccessToken(default));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task UnsafeFilePermissionsAndInvalidGrantsDoNotExposeCredentials()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var handler = new TokenHandler(HttpStatusCode.BadRequest);
        using var credentials = new GoogleCalendarCredentials(
            SaveGrant(),
            TimeProvider.System,
            new HttpClient(handler)
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            credentials.GetAccessToken(default).AsTask()
        );
        Assert.Equal("google_reconnect", error.Message);
        File.SetUnixFileMode(Link, UnixFileMode.UserRead | UnixFileMode.GroupRead);
        var rejected = await Assert.ThrowsAsync<ApiErrorException>(() =>
            credentials.GetAccessToken(default).AsTask()
        );
        Assert.Equal("google_reconnect", rejected.Message);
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

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
