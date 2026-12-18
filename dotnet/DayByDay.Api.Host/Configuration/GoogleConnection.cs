using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleConnection;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleConnection(
    Machine machine,
    TimeProvider clock,
    HttpClient http,
    IHttpContextAccessor context,
    string? directory = null
) : IGoogleConnection, IDisposable
{
    private const string Redirect = "https://localhost:7443/";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenUrl = "https://oauth2.googleapis.com/token";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(4);
    private static readonly string[] Scopes = [GoogleCalendarGrant.Scope, GoogleCalendarGrant.TasksScope];
    private readonly string? folder = directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR");
    private readonly Lock gate = new();
    private Pending? pending;
    private ITimer? timer;
    private long revision;

    private sealed class Pending(GoogleAuthorizeRequestDto client, string binding, DateTimeOffset expires)
    {
        public GoogleAuthorizeRequestDto Client { get; } = client;
        public string Binding { get; } = binding;
        public DateTimeOffset ExpiresUtc { get; } = expires;
        public string State { get; } = Crypto.Token();
        public string Verifier { get; } = Crypto.Token();
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("token_type")]
        public string? TokenType { get; init; }

        public string? Scope { get; init; }
    }

    public Task<string> Authorize(GoogleAuthorizeRequestDto request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = GrantPath();
        if (
            request.ClientId is not { Length: > 28 and <= 256 }
            || !request.ClientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
            || request.ClientId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.'))
            || request.ClientSecret is not { Length: > 0 and <= 512 }
            || request.ClientSecret.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
        )
        {
            throw new ApiErrorException("google_setup_invalid");
        }

        var attempt = new Pending(request, Binding(), clock.GetUtcNow().Add(Lifetime));
        lock (gate)
        {
            CancelPending();
            pending = attempt;
            timer = clock.CreateTimer(Expire, null, Lifetime, Timeout.InfiniteTimeSpan);
        }

        var challenge = WebEncoders.Base64UrlEncode(
            SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))
        );
        var url = QueryHelpers.AddQueryString(
            AuthorizeUrl,
            new Dictionary<string, string?>
            {
                ["client_id"] = request.ClientId,
                ["redirect_uri"] = Redirect,
                ["response_type"] = "code",
                ["scope"] = string.Join(" ", Scopes),
                ["access_type"] = "offline",
                ["prompt"] = "consent",
                ["state"] = attempt.State,
                ["code_challenge_method"] = "S256",
                ["code_challenge"] = challenge,
            }
        );
        return Task.FromResult(url);
    }

    public async Task<bool> Connect(GoogleConnectRequestDto request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = GrantPath();
        var binding = Binding();
        Pending attempt;
        long version;
        lock (gate)
        {
            attempt = pending ?? throw InvalidConsent();
            if (
                attempt.ExpiresUtc <= clock.GetUtcNow()
                || request.State is not { Length: 64 }
                || !Crypto.Equal(attempt.State, request.State)
                || !Crypto.Equal(attempt.Binding, binding)
                || string.IsNullOrWhiteSpace(request.Code)
                || request.Code.Length > 4096
            )
            {
                throw InvalidConsent();
            }
            // Consume the verifier before any network call, including failed exchanges.
            CancelPending();
            version = revision;
        }

        try
        {
            var grant = await Exchange(attempt, request.Code, ct);
            var ciphertext = machine.Protect(GoogleCalendarGrant.Purpose, grant);
            lock (gate)
            {
                // A newer sign-in or disconnect wins even if a previous token exchange finishes late.
                if (revision != version || attempt.ExpiresUtc <= clock.GetUtcNow())
                {
                    throw InvalidConsent();
                }
                ct.ThrowIfCancellationRequested();
                Save(target, Convert.ToBase64String(ciphertext), ct);
            }
            return true;
        }
        catch (Exception error)
            when (error
                    is IOException
                        or UnauthorizedAccessException
                        or HttpRequestException
                        or JsonException
                        or FormatException
                        or CryptographicException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw Unavailable();
        }
    }

    public Task<bool> Disconnect(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Binding();
        var target = GrantPath();
        try
        {
            lock (gate)
            {
                CancelPending();
                File.Delete(target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Unavailable();
        }
        return Task.FromResult(true);
    }

    private async Task<GoogleCalendarGrant> Exchange(Pending attempt, string code, CancellationToken ct)
    {
        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["client_id"] = attempt.Client.ClientId,
                ["client_secret"] = attempt.Client.ClientSecret,
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = attempt.Verifier,
                ["redirect_uri"] = Redirect,
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        if (
            response.StatusCode
            is HttpStatusCode.BadRequest
                or HttpStatusCode.Unauthorized
                or HttpStatusCode.Forbidden
        )
        {
            throw InvalidConsent();
        }
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (
            result?.RefreshToken is not { Length: > 0 and <= 8192 }
            || !string.Equals(result.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            || result.Scope == null
            || !Scopes.All(result.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains)
        )
        {
            throw InvalidConsent();
        }
        return new GoogleCalendarGrant
        {
            ClientId = attempt.Client.ClientId,
            ClientSecret = attempt.Client.ClientSecret,
            RefreshToken = result.RefreshToken,
        };
    }

    private string Binding()
    {
        var request = context.HttpContext?.Request;
        if (
            request is not { IsHttps: true }
            || request.Host.Value != "localhost:7443"
            || request.Cookies[SessionCookies.Cookie] is not { Length: 64 } session
            || request.Cookies[SessionCookies.Anti] is not { Length: 64 } csrf
        )
        {
            throw ApiErrorException.Denied;
        }
        return Crypto.Digest($"google/{session}/{csrf}");
    }

    private string GrantPath()
    {
        if (folder == null || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
        {
            throw Unavailable();
        }
        return Path.Combine(folder, GoogleCalendarGrant.FileName);
    }

    private static void Save(string target, string encrypted, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            throw Unavailable();
        }
        var temporary = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (
                var file = new FileStream(
                    temporary,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    }
                )
            )
            {
                file.Write(Encoding.ASCII.GetBytes(encrypted));
                file.Flush(flushToDisk: true);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private void Expire(object? state)
    {
        lock (gate)
        {
            if (pending?.ExpiresUtc <= clock.GetUtcNow())
            {
                CancelPending();
            }
        }
    }

    private void CancelPending()
    {
        timer?.Dispose();
        timer = null;
        pending = null;
        revision++;
    }

    private static ApiErrorException InvalidConsent() => new("google_consent_invalid");

    private static ApiErrorException Unavailable() => new("google_calendar_unavailable", 502);

    public void Dispose()
    {
        lock (gate)
        {
            CancelPending();
        }
        http.Dispose();
    }
}
