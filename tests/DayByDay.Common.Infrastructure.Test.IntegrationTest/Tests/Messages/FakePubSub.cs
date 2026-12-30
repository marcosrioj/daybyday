using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Models.Messages.Dtos.Email;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// The service that says that a mailbox changed. It signs its calls the way Google does, and publishes the key with which
// a signature is checked.
internal sealed class FakePubSub : HttpMessageHandler
{
    public const string Topic = "projects/sample-project/topics/daybyday-mail";
    public const string Subscription = "projects/sample-project/subscriptions/daybyday-push";
    public const string Account = "daybyday-push@sample-project.iam.gserviceaccount.com";
    public const string Audience = $"https://{FakeGmail.Hostname}/api/mail/push";

    private readonly RSA key = RSA.Create(2048);

    public required Func<DateTimeOffset> Now { get; init; }

    // How often somebody asked for the published key.
    public int Asked { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal("https://www.googleapis.com/oauth2/v3/certs", request.RequestUri!.AbsoluteUri);
        Asked++;
        var parameters = key.ExportParameters(false);
        var published = new
        {
            kty = "RSA",
            kid = "fixture",
            alg = "RS256",
            use = "sig",
            n = Base64UrlEncoder.Encode(parameters.Modulus),
            e = Base64UrlEncoder.Encode(parameters.Exponent),
        };
        return Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { keys = new[] { published } }),
            }
        );
    }

    public string Token(
        string audience = Audience,
        string email = Account,
        bool verified = true,
        int minutes = 5,
        string issuer = "https://accounts.google.com"
    )
    {
        var now = Now().UtcDateTime;
        var claims = new Dictionary<string, object>
        {
            ["email"] = email,
            ["email_verified"] = verified,
            ["sub"] = "1234567890",
        };
        var signing = new SigningCredentials(
            new RsaSecurityKey(key) { KeyId = "fixture" },
            SecurityAlgorithms.RsaSha256
        );
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = now.AddMinutes(-1),
            NotBefore = now.AddMinutes(-1),
            Expires = now.AddMinutes(minutes),
            Claims = claims,
            SigningCredentials = signing,
        };
        return "Bearer "
            + new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    // It names the mailbox and says nothing about its messages.
    public static EmailPushRequestDto Notice(string address, string subscription = Subscription) =>
        new(
            new(
                Convert.ToBase64String(
                    Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(new { emailAddress = address, historyId = 1_001 })
                    )
                ),
                "1"
            ),
            subscription
        );

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            key.Dispose();
        }
        base.Dispose(disposing);
    }
}
