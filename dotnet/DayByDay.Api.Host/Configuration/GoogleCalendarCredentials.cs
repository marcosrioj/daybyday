using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleCalendarCredentials(GoogleGrantStore grants, TimeProvider clock, HttpClient http)
    : IGoogleCalendarCredentials,
        IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? currentRefresh;
    private string? token;
    private DateTimeOffset refreshAt;

    private sealed record Response(
        [property: JsonPropertyName("access_token")] string? Access,
        [property: JsonPropertyName("token_type")] string? Type,
        [property: JsonPropertyName("expires_in")] int Seconds
    );

    public async ValueTask<string?> GetAccessToken(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            // Check the active account and grant even when an access token is cached.
            if (grants.Settings() is not { } client || grants.Read(client) is not { } grant)
            {
                currentRefresh = token = null;
                return null;
            }

            var now = clock.GetUtcNow();
            if (currentRefresh == grant.RefreshToken && now < refreshAt)
            {
                return token;
            }

            var result = await Refresh(client, grant, ct);
            currentRefresh = grant.RefreshToken;
            token = result.Access;
            refreshAt = now.AddSeconds(Math.Max(0, result.Seconds - 90));
            return token;
        }
        catch (JsonException)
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

    private async Task<Response> Refresh(
        GoogleGrantStore.Client client,
        GoogleCalendarGrant grant,
        CancellationToken ct
    )
    {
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
        return result;
    }

    public void Dispose()
    {
        gate.Dispose();
        http.Dispose();
    }
}
