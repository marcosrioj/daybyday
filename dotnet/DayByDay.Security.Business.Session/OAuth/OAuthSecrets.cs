using System.Security.Cryptography;
using System.Text;
using DayByDay.Models.Security.Constants;

namespace DayByDay.Security.Business.Session.OAuth;

internal static class OAuthSecrets
{
    // Tokens and codes are 32 random bytes in lowercase hex, the same shape as the static MCP key.
    public static string Random() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string ClientId() =>
        Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    public static bool ValidChallenge(string? value) =>
        value is { Length: 43 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static bool ValidVerifier(string? value) =>
        value is { Length: >= 43 and <= 128 }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~');

    // PKCE with S256: the challenge is the unpadded base64url SHA-256 of the verifier.
    public static bool Matches(string verifier, string challenge)
    {
        var expected = Convert
            .ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(challenge)
        );
    }

    // What a client gets that asks for nothing in particular. Text messages hold what other people wrote and carry costs, so
    // a client has to name them.
    public static readonly string[] ReadScopes =
    [
        McpScopes.PlanningRead,
        McpScopes.MemoryRead,
        McpScopes.EmailRead,
        McpScopes.ActivityRead,
    ];

    public static readonly string[] AllScopes =
    [
        McpScopes.ActivityRead,
        McpScopes.ActivityWrite,
        McpScopes.PlanningRead,
        McpScopes.PlanningWrite,
        McpScopes.MemoryRead,
        McpScopes.MemoryWrite,
        McpScopes.EmailRead,
        McpScopes.EmailSend,
        McpScopes.EmailWrite,
        McpScopes.Reprocess,
        McpScopes.SmsRead,
        McpScopes.SmsWrite,
        McpScopes.SmsSend,
    ];

    // An absent scope asks for read access. A scope the server does not know is an error, never ignored.
    public static string[]? ParseScopes(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ReadScopes;
        }
        var scopes = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return McpScopes.IsValid(scopes) ? scopes : null;
    }

    public static string[] SplitScopes(string value) =>
        value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public static bool ValidRedirect(string value)
    {
        if (
            value.Length is 0 or > 512
            || value.Any(char.IsControl)
            || value.Contains('#')
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length != 0
        )
        {
            return false;
        }
        return uri.Scheme switch
        {
            "https" => uri.Host.Length != 0,
            // A native client listens on the loopback address with any port (RFC 8252).
            "http" => uri.IsLoopback,
            // A private-use scheme must be a reversed domain name, so it cannot be javascript: or data:.
            var scheme => scheme.Contains('.'),
        };
    }
}
