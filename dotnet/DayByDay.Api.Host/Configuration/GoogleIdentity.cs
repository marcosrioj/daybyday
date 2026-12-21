using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Api.Host.Configuration;

// Google rotates its public signing keys. Trust only its fixed HTTPS JWKS endpoint.
internal sealed class GoogleIdentity(HttpClient http, TimeProvider clock) : IDisposable
{
    private const string Certificates = "https://www.googleapis.com/oauth2/v3/certs";
    private readonly SemaphoreSlim gate = new(1, 1);
    private IList<SecurityKey>? keys;
    private DateTimeOffset expires;

    // allowOthers lets any verified Google account through, for member sign-in. Setup and integrations
    // still need the owner's email.
    public async Task<(string Subject, string Email)> Verify(
        string idToken,
        GoogleGrantStore.Client client,
        string nonce,
        CancellationToken ct,
        bool allowOthers = false
    )
    {
        var rules = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = await SigningKeys(ct),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = client.Id,
            IgnoreTrailingSlashWhenValidatingAudience = false,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero,
        };
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, rules);
        if (
            !result.IsValid
            || result.SecurityToken is not JsonWebToken token
            || !token.Audiences.SequenceEqual([client.Id])
            || token.TryGetPayloadValue<string>("azp", out var presenter) && presenter != client.Id
            || token.Subject is not { Length: > 0 and <= 255 } subject
            || string.IsNullOrWhiteSpace(subject)
            || !token.TryGetPayloadValue<string>("nonce", out var actualNonce)
            || actualNonce != nonce
            || !token.TryGetPayloadValue<bool>("email_verified", out var verified)
            || !verified
            || !token.TryGetPayloadValue<string>("email", out var email)
            || email is not { Length: > 0 and <= 320 }
            || !allowOthers && !string.Equals(client.Owner, email, StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }
        return (subject, email);
    }

    private async Task<IList<SecurityKey>> SigningKeys(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (keys != null && expires > clock.GetUtcNow())
            {
                return keys;
            }
            using var response = await http.GetAsync(Certificates, ct);
            response.EnsureSuccessStatusCode();
            keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync(ct)).GetSigningKeys();
            expires = clock.GetUtcNow().Add(response.Headers.CacheControl?.MaxAge ?? TimeSpan.FromMinutes(5));
            return keys;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}
