using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;
using DayByDay.Tools.Integrations;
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
    public void ACallbackIsTimeLimitedAndCannotBeReplayed()
    {
        var clock = new FixedClock();
        var auth = new Authorization("issued", clock);
        var query = HttpUtility.ParseQueryString(auth.Start().Query);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(43, query["code_challenge"]!.Length);
        Assert.Equal("issued", query["client_id"]);
        var prefix = auth.Callback + "?code=sample&state=";
        Assert.Throws<ProviderError>(() => auth.Validate(prefix + "wrong"));
        var callback = prefix + query["state"];
        Assert.Throws<ProviderError>(() => auth.Validate(callback + "&state=sample"));
        Assert.Throws<ProviderError>(() => auth.Validate(callback.Replace("127.0.0.1", "localhost")));
        Assert.Equal("sample", auth.Validate(callback));
        Assert.Throws<ProviderError>(() => auth.Validate(callback));
        var next = new Authorization("issued", clock);
        var state = HttpUtility.ParseQueryString(next.Start().Query)["state"];
        clock.Now = clock.Now.AddMinutes(5);
        Assert.Throws<ProviderError>(() => next.Validate(prefix + state));
    }

    [Fact]
    public void DecliningConsumesTheAttempt()
    {
        var login = new Authorization("id", TimeProvider.System);
        var state = HttpUtility.ParseQueryString(login.Start().Query)["state"];
        var callback = login.Callback + "?state=" + state;
        Assert.Equal(
            "consent_denied",
            Assert.Throws<ProviderError>(() => login.Validate(callback + "&error=access_denied")).Message
        );
        Assert.Throws<ProviderError>(() => login.Validate(callback + "&code=test"));
    }

    [Fact]
    public async Task ListenerStartsBeforeBrowserAndRejectsPortCollision()
    {
        var auth = new Authorization("issued", TimeProvider.System);
        var port = new Uri(auth.Callback).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var taken = new TcpListener(IPAddress.Loopback, port))
        {
            taken.Start();
            await Assert.ThrowsAsync<SocketException>(() =>
                auth.ReceiveAsync(_ => throw new InvalidOperationException(), timeout.Token)
            );
        }
        using var browser = new TcpClient();
        var received = await auth.ReceiveAsync(
            url =>
            {
                browser.Connect(IPAddress.Loopback, port);
                var state = HttpUtility.ParseQueryString(url.Query)["state"];
                var request =
                    $"GET /?code=test&state={state} HTTP/1.1\r\n" + $"Host: 127.0.0.1:{port}\r\n\r\n";
                browser.GetStream().Write(Encoding.ASCII.GetBytes(request));
            },
            timeout.Token
        );
        Assert.Equal("test", received);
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
    [InlineData("api.openai.com")]
    [InlineData("auth.openai.com")]
    [InlineData("api.openai.com.invalid")]
    [InlineData("www.googleapis.com.invalid")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("accounts.google.com")]
    [InlineData("example.com")]
    public void RefusesUnrecognizedDestinations(string host) => Assert.False(ProviderHttp.AllowedHost(host));
}
