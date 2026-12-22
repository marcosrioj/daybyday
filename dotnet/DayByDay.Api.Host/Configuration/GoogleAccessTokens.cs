using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Access tokens for each user's Google grant, the owner's included. The refresh token comes from the encrypted vault
// and the client from the host's environment. A token is kept for each user until just before it expires. The owner's
// optional schedule grant has its own client and its own cached token.
public sealed class GoogleAccessTokens(
    IGoogleGrantVault vault,
    GoogleClients clients,
    TimeProvider clock,
    HttpClient http
) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentDictionary<
        (Guid User, bool Schedule),
        (string Refresh, string Token, DateTimeOffset RefreshAt)
    > cache = new();

    private sealed record Response(
        [property: JsonPropertyName("access_token")] string? Access,
        [property: JsonPropertyName("token_type")] string? Type,
        [property: JsonPropertyName("expires_in")] int Seconds
    );

    public ValueTask<string?> GetAccessToken(Guid userId, CancellationToken ct) => Token(userId, false, ct);

    // Reads task schedules for the owner. It never uses the standard client or the standard grant.
    public ValueTask<string?> GetScheduleToken(CancellationToken ct) => Token(OwnerUser.OwnerId, true, ct);

    private async ValueTask<string?> Token(Guid userId, bool schedule, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        var key = (userId, schedule);
        try
        {
            var client = schedule ? clients.Schedule : clients.Standard;
            var grant = client == null ? null : await vault.Get(userId, ct);
            var (id, refresh) = schedule
                ? (grant?.Schedule?.ClientId, grant?.Schedule?.RefreshToken)
                : (grant?.ClientId, grant?.RefreshToken);
            // A grant given to another client is not this installation's. The user connects again.
            if (client == null || refresh == null || id != client.Id)
            {
                cache.TryRemove(key, out _);
                return null;
            }
            var now = clock.GetUtcNow();
            if (cache.TryGetValue(key, out var cached) && cached.Refresh == refresh && now < cached.RefreshAt)
            {
                return cached.Token;
            }
            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["client_id"] = client.Id,
                    ["client_secret"] = client.Secret,
                    ["refresh_token"] = refresh,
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
            cache[key] = (refresh, result.Access, now.AddSeconds(Math.Max(0, result.Seconds - 90)));
            return result.Access;
        }
        catch (System.Text.Json.JsonException)
        {
            throw new ApiErrorException("google_reconnect", 503);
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
