using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using DayByDay.Tools.Integrations;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using Authorization = DayByDay.Tools.Integrations.Authorization;

namespace DayByDay.Tools.Test.Integrations;

public sealed class AuthorizationTests
{
    private sealed class FixedClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void DynamicRegistrationIsTimeLimitedAndCannotBeReplayed()
    {
        var clock = new FixedClock();
        var auth = new Authorization(AccountProvider.ChatGpt, Authorization.Dynamic, clock);
        var query = HttpUtility.ParseQueryString(auth.Start(Guid.NewGuid()).Query);
        Assert.Equal("DayByDay", query["agent_name_hint"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(43, query["code_challenge"]!.Length);
        Assert.NotEqual(query["nonce"], query["state"]);
        var prefix = auth.Callback + "?code=sample&client_id=issued&state=";
        Assert.Throws<ProviderError>(() => auth.Validate(prefix + "wrong"));
        var callback = prefix + query["state"];
        Assert.Throws<ProviderError>(() => auth.Validate(callback + "&state=sample"));
        Assert.Throws<ProviderError>(() => auth.Validate(callback.Replace("127.0.0.1", "localhost")));
        Assert.Equal(("sample", "issued"), auth.Validate(callback));
        Assert.Throws<ProviderError>(() => auth.Validate(callback));
        var next = new Authorization(AccountProvider.ChatGpt, "issued", clock);
        var state = HttpUtility.ParseQueryString(next.Start(Guid.NewGuid()).Query)["state"];
        clock.Now = clock.Now.AddMinutes(5);
        Assert.Throws<ProviderError>(() => next.Validate(prefix + state));
    }

    [Fact]
    public void DecliningConsumesTheAttempt()
    {
        var login = new Authorization(AccountProvider.OneDrive, "id", TimeProvider.System);
        var state = HttpUtility.ParseQueryString(login.Start(default).Query)["state"];
        var callback = login.Callback + "?state=" + state;
        Assert.Equal(
            "consent_denied",
            Assert.Throws<ProviderError>(() => login.Validate(callback + "&error=access_denied")).Message
        );
        Assert.Throws<ProviderError>(() => login.Validate(callback + "&code=test"));
    }

    [Fact]
    public async Task OidcRequiresValidSignatureNonceIssuerAndAudience()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa);
        var auth = new Authorization(AccountProvider.ChatGpt, "issued", TimeProvider.System);
        var nonce = HttpUtility.ParseQueryString(auth.Start(Guid.NewGuid()).Query)["nonce"]!;
        string Issue(string audience, string issuer, string challenge) =>
            new JsonWebTokenHandler().CreateToken(
                new SecurityTokenDescriptor
                {
                    Audience = audience,
                    Issuer = issuer,
                    Expires = DateTime.UtcNow.AddMinutes(5),
                    Claims = new Dictionary<string, object> { ["sub"] = "fixture", ["nonce"] = challenge },
                    SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
                }
            );
        var good = Issue("issued", Authorization.Issuer, nonce);
        Assert.Equal("fixture", await auth.VerifyIdentityAsync(good, "issued", [key]));
        using var other = RSA.Create(2048);
        await Assert.ThrowsAsync<ProviderError>(() =>
            auth.VerifyIdentityAsync(good, "issued", [new RsaSecurityKey(other)])
        );
        await Assert.ThrowsAsync<ProviderError>(() => auth.VerifyIdentityAsync(good, "other", [key]));
        await Assert.ThrowsAsync<ProviderError>(() =>
            auth.VerifyIdentityAsync(Issue("issued", "https://invalid.test", nonce), "issued", [key])
        );
        await Assert.ThrowsAsync<ProviderError>(() =>
            auth.VerifyIdentityAsync(Issue("issued", Authorization.Issuer, "wrong"), "issued", [key])
        );
    }

    [Fact]
    public async Task ListenerStartsBeforeBrowserAndRejectsPortCollision()
    {
        var auth = new Authorization(AccountProvider.ChatGpt, Authorization.Dynamic, TimeProvider.System);
        var port = new Uri(auth.Callback).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var taken = new TcpListener(IPAddress.Loopback, port))
        {
            taken.Start();
            await Assert.ThrowsAsync<SocketException>(() =>
                auth.ReceiveAsync(Guid.NewGuid(), _ => throw new InvalidOperationException(), timeout.Token)
            );
        }
        using var browser = new TcpClient();
        var received = await auth.ReceiveAsync(
            Guid.NewGuid(),
            url =>
            {
                browser.Connect(IPAddress.Loopback, port);
                var state = HttpUtility.ParseQueryString(url.Query)["state"];
                var request =
                    $"GET /auth/callback?code=test&state={state}&client_id=issued HTTP/1.1\r\n"
                    + $"Host: 127.0.0.1:{port}\r\n\r\n";
                browser.GetStream().Write(Encoding.ASCII.GetBytes(request));
            },
            timeout.Token
        );
        Assert.Equal(("test", "issued"), received);
        using var reader = new StreamReader(browser.GetStream(), Encoding.ASCII);
        var response = await reader.ReadToEndAsync(timeout.Token);
        Assert.EndsWith("Return to the DayByDay terminal to check the result.", response);
        Assert.DoesNotContain("code=test", response);
        Assert.DoesNotContain("state=", response);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("192.168.1.9")]
    [InlineData("172.17.0.1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::1")]
    public void RejectsPrivateAddresses(string ip) =>
        Assert.False(ProviderHttp.IsPublic(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("http://caldav.icloud.com/")]
    [InlineData("https://caldav.icloud.com.invalid/")]
    [InlineData("https://foo@p01-caldav.icloud.com/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://x.1drv.com:444/")]
    [InlineData("https://x.1drv.com.invalid/")]
    public void RefusesUnsafeTargets(string address)
    {
        Assert.Throws<ProviderError>(() => ProviderHttp.Validate(new Uri(address), true));
        Assert.Throws<ProviderError>(() => ProviderHttp.Validate(new Uri(address)));
    }
}
