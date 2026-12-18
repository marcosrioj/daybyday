using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Api.Host.Configuration;

// This listener is private to Docker. Every request, including static assets and
// WebSocket handshakes, needs an Access application JWT for this exact hostname.
public sealed partial class AccessIngress(
    Machine machine,
    McpIngress tunnel,
    HttpClient http,
    TimeProvider clock
) : IDisposable
{
    public const int Port = 8082;

    private sealed record Policy(string Hostname, string Team, string Audience);

    private readonly SemaphoreSlim gate = new(1, 1);
    private string? currentIssuer;
    private DateTimeOffset expires;
    private IList<SecurityKey>? keys;

    [GeneratedRegex(@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\z")]
    private static partial Regex TeamName();

    private static ApiErrorException Denied() => new("access_denied", 403);

    public async Task<string> Authorize(HttpContext context)
    {
        var request = context.Request;
        var hostname = tunnel.Hostname;
        var headers = request.Headers;
        if (
            context.Connection.LocalPort != Port
            || hostname == null
            || !string.Equals(hostname, request.Host.Value, StringComparison.OrdinalIgnoreCase)
            || headers["X-Forwarded-Proto"] != "https"
            || !IPAddress.TryParse(headers["CF-Connecting-IP"], out _)
            || headers["Cf-Access-Jwt-Assertion"].Count != 1
            || headers["Cf-Access-Jwt-Assertion"][0] is not { Length: > 0 and <= 16384 } jwt
            || !WebRoute(request)
        )
        {
            throw Denied();
        }

        try
        {
            var policy = JsonSerializer.Deserialize<Policy>(machine.Read("web-access.json"));
            if (
                policy == null
                || policy.Hostname != hostname
                || !TeamName().IsMatch(policy.Team)
                || policy.Audience.Length != 64
                || !policy.Audience.All(char.IsAsciiHexDigit)
            )
            {
                throw Denied();
            }
            var issuer = $"https://{policy.Team}.cloudflareaccess.com";
            var rules = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = await SigningKeys(issuer, context.RequestAborted),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidIssuer = issuer,
                ValidAudience = policy.Audience,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ClockSkew = TimeSpan.FromSeconds(30),
            };
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(jwt, rules);
            if (
                !result.IsValid
                || result.SecurityToken is not JsonWebToken token
                || string.IsNullOrWhiteSpace(token.Subject)
                || !token.TryGetPayloadValue<string>("type", out var type)
                || type != "app"
                || !token.TryGetPayloadValue<string>("email", out var email)
                || string.IsNullOrWhiteSpace(email)
            )
            {
                throw Denied();
            }
            return hostname;
        }
        catch (Exception error)
            when (error is not ApiErrorException && !context.RequestAborted.IsCancellationRequested)
        {
            // Missing local policy, invalid signatures and key service failures all fail closed.
            throw Denied();
        }
    }

    private static bool WebRoute(HttpRequest request)
    {
        var path = request.Path;
        if (path.StartsWithSegments("/api"))
        {
            return path.Value
                    is "/api/session"
                        or "/api/session/unlock"
                        or "/api/session/activity"
                        or "/api/session/lock"
                        or "/api/webauthn/options"
                || path.StartsWithSegments("/api/planning/calendar")
                || path.StartsWithSegments("/api/planning/google-tasks")
                || path.StartsWithSegments("/api/automation");
        }
        return path == "/hub"
            || (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                && (
                    path.Value is "/" or "/index.html" or "/theme.js" or "/day.svg"
                    || path.StartsWithSegments("/assets")
                );
    }

    private async Task<IList<SecurityKey>> SigningKeys(string issuer, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (currentIssuer == issuer && keys != null && expires > clock.GetUtcNow())
            {
                return keys;
            }
            var jwks = await http.GetStringAsync(issuer + "/cdn-cgi/access/certs", ct);
            keys = new JsonWebKeySet(jwks).GetSigningKeys();
            currentIssuer = issuer;
            expires = clock.GetUtcNow().AddMinutes(10);
            return keys;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        http.Dispose();
        gate.Dispose();
    }
}
