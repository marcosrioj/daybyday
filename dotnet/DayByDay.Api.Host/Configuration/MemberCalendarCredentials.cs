using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Access tokens for members' Calendar and Tasks grants. The refresh token comes from the encrypted vault and the
// OAuth client is the owner's. Tokens are cached for each user until just before they expire.
public sealed class MemberCalendarCredentials(
    IGoogleGrantVault vault,
    GoogleGrantStore grants,
    TimeProvider clock,
    HttpClient http
) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentDictionary<
        Guid,
        (string Refresh, string Token, DateTimeOffset RefreshAt)
    > cache = new();

    private sealed record Response(
        [property: JsonPropertyName("access_token")] string? Access,
        [property: JsonPropertyName("token_type")] string? Type,
        [property: JsonPropertyName("expires_in")] int Seconds
    );

    public async ValueTask<string?> GetAccessToken(Guid userId, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (await vault.Get(userId, ct) is not { } grant || grants.Settings() is not { } client)
            {
                cache.TryRemove(userId, out _);
                return null;
            }
            var now = clock.GetUtcNow();
            if (
                cache.TryGetValue(userId, out var cached)
                && cached.Refresh == grant.RefreshToken
                && now < cached.RefreshAt
            )
            {
                return cached.Token;
            }
            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["client_id"] = client.Id,
                    ["client_secret"] = client.Secret,
                    ["refresh_token"] = grant.RefreshToken,
                    ["grant_type"] = "refresh_token",
                }
            );
            using var response = await http.PostAsync(GoogleConnection.TokenUrl, form, ct);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                throw new ApiErrorException("google_reconnect", 503);
            }
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<Response>(ct);
            if (
                result?.Access is not { Length: > 0 and <= 8192 }
                || result.Seconds <= 0
                || !string.Equals(result.Type, "Bearer", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ApiErrorException("google_reconnect", 503);
            }
            cache[userId] = (
                grant.RefreshToken,
                result.Access,
                now.AddSeconds(Math.Max(0, result.Seconds - 90))
            );
            return result.Access;
        }
        catch (Exception error)
            when (error is HttpRequestException or IOException or UnauthorizedAccessException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new ApiErrorException("google_unavailable", 503);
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
