using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Messages.Business.Conversation.Gmail;

// Pub/Sub signs each push with a Google OIDC token for the configured service account and audience.
internal sealed class GmailPushToken(HttpClient http, TimeProvider clock) : IDisposable
{
    private const string Certificates = "https://www.googleapis.com/oauth2/v3/certs";
    private readonly SemaphoreSlim gate = new(1, 1);
    private IList<SecurityKey>? keys;
    private DateTimeOffset expires;

    public async Task Verify(
        string? authorization,
        string audience,
        string serviceAccount,
        CancellationToken ct
    )
    {
        if (
            authorization is not { Length: > 7 and <= 8192 }
            || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }
        var rules = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = await SigningKeys(ct),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = audience,
            IgnoreTrailingSlashWhenValidatingAudience = false,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            LifetimeValidator = (notBefore, expiry, _, _) =>
                expiry > clock.GetUtcNow().UtcDateTime
                && (notBefore == null || notBefore <= clock.GetUtcNow().UtcDateTime.AddMinutes(1)),
        };
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(authorization[7..].Trim(), rules);
        if (
            !result.IsValid
            || result.SecurityToken is not JsonWebToken token
            || !token.Audiences.SequenceEqual([audience])
            || !token.TryGetPayloadValue<bool>("email_verified", out var verified)
            || !verified
            || !token.TryGetPayloadValue<string>("email", out var email)
            || !string.Equals(email, serviceAccount, StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }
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
            if (!response.IsSuccessStatusCode)
            {
                throw new ApiErrorException("email_unavailable", 503);
            }
            keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync(ct)).GetSigningKeys();
            var lifetime = response.Headers.CacheControl?.MaxAge ?? TimeSpan.FromMinutes(5);
            expires = clock
                .GetUtcNow()
                .Add(lifetime > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : lifetime);
            return keys;
        }
        catch (HttpRequestException)
        {
            throw new ApiErrorException("email_unavailable", 503);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        gate.Dispose();
        http.Dispose();
    }
}
