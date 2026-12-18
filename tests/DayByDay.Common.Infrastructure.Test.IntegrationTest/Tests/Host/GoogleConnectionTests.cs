using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleConnection;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class GoogleConnectionTests : IDisposable
{
    private const string CustomClient = "fixture-2026.apps.googleusercontent.com";
    private const string GrantScopes = GoogleCalendarGrant.Scope + " " + GoogleCalendarGrant.TasksScope;
    private const string Redirect = "https://localhost:7443/";
    private static readonly GoogleAuthorizeRequestDto Client = new()
    {
        ClientId = CustomClient,
        ClientSecret = "fixture-secret",
    };
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    private readonly Clock clock = new();
    private readonly Browser browser = new();
    private readonly TokenEndpoint google = new();
    private readonly Machine machine;
    private readonly ServiceProvider services;
    private readonly IGoogleConnectionService connection;
    private string Folder => Path.Combine(root, "grant");
    private string FilePath => Path.Combine(Folder, GoogleCalendarGrant.FileName);

    public GoogleConnectionTests()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(
            Path.Combine(root, "machine"),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        );
        machine = new Machine(root);
        browser.SwitchSession();
        services = new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleConnection>(_ => new GoogleConnection(
                machine,
                clock,
                new HttpClient(google),
                browser,
                Folder
            ))
            .BuildServiceProvider();
        connection = services.GetRequiredService<IGoogleConnectionService>();
    }

    [Fact]
    public async Task BrowserSignInBindsPkceAndPersistsOnlyAProtectedRefreshGrant()
    {
        var url = new Uri(await connection.Authorize(Client, default));
        Assert.Equal("https://accounts.google.com/o/oauth2/v2/auth", url.GetLeftPart(UriPartial.Path));
        Assert.DoesNotContain(Client.ClientSecret, url.AbsoluteUri);
        var parameters = QueryHelpers.ParseQuery(url.Query);
        Assert.Equal(CustomClient, parameters["client_id"].ToString());
        Assert.Equal(GrantScopes, parameters["scope"].ToString());
        Assert.Equal("offline", parameters["access_type"].ToString());
        Assert.Equal("consent", parameters["prompt"].ToString());
        Assert.Equal(Redirect, parameters["redirect_uri"].ToString());
        Assert.Equal("S256", parameters["code_challenge_method"].ToString());
        var callback = Callback(parameters["state"].ToString());
        Assert.True(await connection.Connect(callback, default));
        Assert.Equal("authorization_code", google.Form["grant_type"].ToString());
        Assert.Equal(Redirect, google.Form["redirect_uri"].ToString());
        Assert.Equal(Client.ClientSecret, google.Form["client_secret"].ToString());
        Assert.Equal("fixture-code", google.Form["code"].ToString());
        var verifier = google.Form["code_verifier"].ToString();
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        Assert.Equal(challenge, parameters["code_challenge"].ToString());
        Assert.DoesNotContain(verifier, url.AbsoluteUri);

        var ciphertext = await File.ReadAllTextAsync(FilePath);
        Assert.DoesNotContain("fixture", ciphertext);
        var grant = machine.Verify<GoogleCalendarGrant>(
            GoogleCalendarGrant.Purpose,
            Convert.FromBase64String(ciphertext)
        );
        Assert.Equal(CustomClient, grant.ClientId);
        Assert.Equal("fixture-refresh", grant.RefreshToken);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
        }
        await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(callback, default));
        Assert.Equal(1, google.Calls);
        Assert.True(await connection.Disconnect(default));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Folder));
    }

    [Fact]
    public async Task InvalidExpiredAndCrossSessionStatesCannotReachGoogle()
    {
        var callback = await Begin();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            connection.Connect(Callback(Crypto.Token()), default)
        );
        browser.SwitchSession();
        await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(callback, default));
        var expired = await Begin();
        clock.Advance();
        await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(expired, default));
        var cancelled = await Begin();
        await connection.Disconnect(default);
        await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(cancelled, default));
        Assert.Equal(0, google.Calls);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task ARemoteOriginCannotStartConsentEvenWithSessionCookies()
    {
        browser.HttpContext!.Request.Host = new HostString("calendar.example.com");
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => connection.Authorize(Client, default));
        Assert.Equal("access_denied", error.Message);
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task MissingScopePreservesExistingGrantAndConsumesState()
    {
        Assert.True(await connection.Connect(await Begin(), default));
        var encrypted = await File.ReadAllTextAsync(FilePath);
        google.Scope = GoogleCalendarGrant.Scope;
        var callback = await Begin();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(callback, default));
        Assert.Equal("google_consent_invalid", error.Message);
        await Assert.ThrowsAsync<ApiErrorException>(() => connection.Connect(callback, default));
        Assert.Equal(2, google.Calls);
        Assert.Equal(encrypted, await File.ReadAllTextAsync(FilePath));
    }

    [Fact]
    public async Task DisconnectWinsOverAResponseInFlight()
    {
        google.Wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = connection.Connect(await Begin(), default);
        await google.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await connection.Disconnect(default);
        google.Wait.SetResult();
        await Assert.ThrowsAsync<ApiErrorException>(() => result);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task NoConfiguredDirectoryFailsBeforeConsent()
    {
        Directory.Delete(Folder);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => connection.Authorize(Client, default));
        Assert.Equal("google_calendar_unavailable", error.Message);
        Assert.Equal(0, google.Calls);
    }

    private async Task<GoogleConnectRequestDto> Begin()
    {
        var url = new Uri(await connection.Authorize(Client, default));
        return Callback(QueryHelpers.ParseQuery(url.Query)["state"].ToString());
    }

    private static GoogleConnectRequestDto Callback(string state) =>
        new() { Code = "fixture-code", State = state };

    private sealed class Browser : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }

        public void SwitchSession()
        {
            HttpContext = new DefaultHttpContext();
            HttpContext.Request.Scheme = "https";
            HttpContext.Request.Host = new HostString("localhost:7443");
            HttpContext.Request.Headers.Cookie =
                $"{SessionCookies.Cookie}={Crypto.Token()}; {SessionCookies.Anti}={Crypto.Token()}";
        }
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance() => now = now.AddMinutes(5);
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Dictionary<string, StringValues> Form { get; private set; } = [];
        public string Scope { get; set; } = GrantScopes;
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource? Wait { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri!.AbsoluteUri);
            Form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
            Started.TrySetResult();
            if (Wait != null)
            {
                await Wait.Task.WaitAsync(ct);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new
                    {
                        access_token = "fixture-access",
                        expires_in = 3600,
                        token_type = "Bearer",
                        refresh_token = "fixture-refresh",
                        scope = Scope,
                    }
                ),
            };
        }
    }

    public void Dispose()
    {
        services.Dispose();
        Directory.Delete(root, recursive: true);
    }
}
