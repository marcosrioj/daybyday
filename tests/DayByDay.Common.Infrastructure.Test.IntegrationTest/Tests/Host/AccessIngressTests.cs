using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class AccessIngressTests : IDisposable
{
    private const string Host = "planner.example.com";
    private const string Issuer = "https://fixture.cloudflareaccess.com";
    private static readonly string Audience = new('a', 64);
    private readonly string directory = Directory.CreateTempSubdirectory().FullName;
    private readonly RSA rsa = RSA.Create(2048);

    [Fact]
    public async Task AccessNeedsLocalPolicyValidSignatureAudienceAndHumanIdentity()
    {
        var handler = new Certificates(rsa.ExportParameters(false));
        using var access = new AccessIngress(
            new Machine(directory),
            new McpIngress(Host),
            new HttpClient(handler),
            TimeProvider.System
        );
        var path = Path.Combine(directory, "web-access.json");
        var valid = Token(rsa);
        await Denied(access, Request(valid));
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(
                new
                {
                    Hostname = Host,
                    Team = "fixture",
                    Audience,
                }
            )
        );
        await Denied(access, Request(null));
        await Denied(access, Request(valid, "/api/mcp-access"));
        await Denied(access, Request(valid, "/api/planning/google/connect"));
        await Denied(access, Request(valid, "/api/session/setup"));
        await Denied(access, Request(valid, "/api/openapi/v1.json"));
        await Denied(access, Request(valid, "/api/mcp"));
        var other = Request(valid);
        other.Request.Host = new HostString("other.example.com");
        await Denied(access, other);
        Assert.Equal(0, handler.Requests);
        Assert.Equal(Host, await access.Authorize(Request(valid)));
        Assert.Equal(Host, await access.Authorize(Request(valid, "/api/planning/google-tasks")));
        using var wrong = RSA.Create(2048);
        await Denied(access, Request(Token(wrong)));
        await Denied(access, Request(Token(rsa, audience: "wrong")));
        await Denied(access, Request(Token(rsa, issuer: "https://other.example.com")));
        await Denied(access, Request(Token(rsa, email: "")));
        await Denied(access, Request(Token(rsa, minutes: -2)));
        File.Delete(path);
        await Denied(access, Request(valid));
        Assert.Equal(1, handler.Requests);
    }

    private static DefaultHttpContext Request(string? jwt, string path = "/")
    {
        var context = new DefaultHttpContext();
        context.Connection.LocalPort = AccessIngress.Port;
        var request = context.Request;
        request.Method = "GET";
        request.Host = new HostString(Host);
        request.Path = path;
        request.Headers["CF-Connecting-IP"] = "192.0.2.10";
        request.Headers["X-Forwarded-Proto"] = "https";
        if (jwt != null)
        {
            request.Headers["Cf-Access-Jwt-Assertion"] = jwt;
        }
        return context;
    }

    private static async Task Denied(AccessIngress access, HttpContext context)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => access.Authorize(context));
        Assert.Equal(403, error.Status);
    }

    private static string Token(
        RSA signer,
        string? audience = null,
        string issuer = Issuer,
        string email = "owner@example.com",
        int minutes = 5
    ) =>
        new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Audience = audience ?? Audience,
                Issuer = issuer,
                NotBefore = DateTime.UtcNow.AddMinutes(-10),
                Expires = DateTime.UtcNow.AddMinutes(minutes),
                SigningCredentials = new SigningCredentials(
                    new RsaSecurityKey(signer) { KeyId = "fixture" },
                    SecurityAlgorithms.RsaSha256
                ),
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = "owner",
                    ["type"] = "app",
                    ["email"] = email,
                },
            }
        );

    private sealed class Certificates(RSAParameters key) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Requests++;
            Assert.Equal(Issuer + "/cdn-cgi/access/certs", request.RequestUri?.AbsoluteUri);
            var jwk = new
            {
                kty = "RSA",
                kid = "fixture",
                alg = "RS256",
                e = Base64UrlEncoder.Encode(key.Exponent!),
                n = Base64UrlEncoder.Encode(key.Modulus!),
            };
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { keys = new[] { jwk } }),
                }
            );
        }
    }

    public void Dispose()
    {
        rsa.Dispose();
        Directory.Delete(directory, recursive: true);
    }
}
