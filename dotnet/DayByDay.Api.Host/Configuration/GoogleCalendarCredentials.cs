using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleCalendarCredentials(
    Machine machine,
    TimeProvider clock,
    HttpClient http,
    string? directory = null
) : IGoogleCalendarCredentials, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly string? folder = directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR");
    private string? ciphertext;
    private string? token;
    private DateTimeOffset refreshAt;

    public async ValueTask<string?> GetAccessToken(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            // Recheck the encrypted grant even on a cache hit so unlinking takes effect immediately.
            if (string.IsNullOrEmpty(folder))
            {
                return null;
            }

            var current = (
                await File.ReadAllTextAsync(Path.Combine(folder, GoogleCalendarGrant.FileName), ct)
            ).Trim();
            var now = clock.GetUtcNow();
            if (current == ciphertext && now < refreshAt)
            {
                return token;
            }

            var grant = machine.Verify<GoogleCalendarGrant>(
                GoogleCalendarGrant.Purpose,
                Convert.FromBase64String(current)
            );
            var result = await Refresh(grant, ct);
            ciphertext = current;
            token = result.Token;
            refreshAt = now.AddSeconds(Math.Max(0, result.Seconds - 90));
            return token;
        }
        catch (FileNotFoundException)
        {
            ciphertext = token = null;
            return null;
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException)
        {
            throw new ApiErrorException("google_reconnect", 503);
        }
        catch (Exception error)
            when (error is HttpRequestException or IOException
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

    private async Task<(string Token, int Seconds)> Refresh(GoogleCalendarGrant grant, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>
        {
            ["client_id"] = grant.ClientId,
            ["refresh_token"] = grant.RefreshToken,
            ["grant_type"] = "refresh_token",
        };
        if (!string.IsNullOrEmpty(grant.ClientSecret))
        {
            fields["client_secret"] = grant.ClientSecret;
        }
        using var form = new FormUrlEncodedContent(fields);
        using var response = await http.PostAsync("https://oauth2.googleapis.com/token", form, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            throw new ApiErrorException("google_reconnect", 503);
        }
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var data = document.RootElement;
        if (
            data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("access_token", out var access)
            || access.ValueKind != JsonValueKind.String
            || access.GetString() is not { Length: > 0 } value
            || !data.TryGetProperty("expires_in", out var expiry)
            || expiry.ValueKind != JsonValueKind.Number
            || !expiry.TryGetInt32(out var seconds)
            || seconds <= 0
            || !data.TryGetProperty("token_type", out var type)
            || type.ValueKind != JsonValueKind.String
            || !string.Equals(type.GetString(), "Bearer", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new ApiErrorException("google_reconnect", 503);
        }
        return (value, seconds);
    }

    public void Dispose()
    {
        gate.Dispose();
        http.Dispose();
    }
}
