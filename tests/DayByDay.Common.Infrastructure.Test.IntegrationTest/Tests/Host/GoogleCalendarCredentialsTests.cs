using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class GoogleCalendarCredentialsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private string Link => Path.Combine(folder, GoogleCalendarGrant.FileName);

    private Machine SaveGrant()
    {
        File.WriteAllText(
            Path.Combine(folder, "machine"),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        );
        var machine = new Machine(folder);
        var encrypted = machine.Protect(
            GoogleCalendarGrant.Purpose,
            new GoogleCalendarGrant
            {
                ClientId = "desktop",
                ClientSecret = "fixture-secret",
                RefreshToken = "fixture-refresh",
            }
        );
        File.WriteAllText(Link, Convert.ToBase64String(encrypted));
        return machine;
    }

    [Fact]
    public async Task ConcurrentReadsRefreshOnceAndRemovingTheGrantStopsAccess()
    {
        var handler = new TokenHandler(HttpStatusCode.OK);
        using var credentials = new GoogleCalendarCredentials(
            SaveGrant(),
            TimeProvider.System,
            new HttpClient(handler),
            folder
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
    public async Task InvalidGrantsAndTamperingDoNotExposeCredentials()
    {
        var handler = new TokenHandler(HttpStatusCode.BadRequest);
        using var credentials = new GoogleCalendarCredentials(
            SaveGrant(),
            TimeProvider.System,
            new HttpClient(handler),
            folder
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            credentials.GetAccessToken(default).AsTask()
        );
        Assert.Equal("google_reconnect", error.Message);
        var bytes = Convert.FromBase64String(File.ReadAllText(Link));
        bytes[^1] ^= 1;
        File.WriteAllText(Link, Convert.ToBase64String(bytes));
        var tampered = await Assert.ThrowsAsync<ApiErrorException>(() =>
            credentials.GetAccessToken(default).AsTask()
        );
        Assert.Equal("google_reconnect", tampered.Message);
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
