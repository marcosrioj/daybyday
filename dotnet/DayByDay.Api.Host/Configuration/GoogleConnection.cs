using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleConnection(GoogleGrantStore grants, TimeProvider clock, HttpClient http)
    : IGoogleConnection,
        IDisposable
{
    internal const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string Redirect = "https://localhost:7443" + SessionCookies.Callback;
    private readonly GoogleGrantStore occurrences = grants.ForOccurrences();
    private static readonly string[] OccurrenceScopes = [GoogleCalendarGrant.TasksScope + ".readonly"];
    private static readonly string[] StandardScopes =
    [
        GoogleCalendarGrant.Scope,
        GoogleCalendarGrant.TasksScope,
    ];

    // Gmail is requested with the standard consent but stays optional. Declining it keeps Tasks and Calendar.
    // Managing mail is optional too. Reading and sending work without it.
    private static readonly string[] MailScopes =
    [
        GoogleCalendarGrant.MailSendScope,
        GoogleCalendarGrant.MailReadScope,
        GoogleCalendarGrant.MailModifyScope,
    ];
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly GoogleIdentity identity = new(http, clock);
    private readonly Lock gate = new();
    private Pending? pending;
    private ITimer? expiry;
    private long revision;

    private sealed class Pending(
        string browser,
        GoogleGrantStore store,
        string[] scopes,
        GoogleGrantStore.Client? original,
        GoogleGrantStore.Client client,
        DateTimeOffset expires
    )
    {
        public GoogleGrantStore Store { get; } = store;
        public string[] Scopes { get; } = scopes;
        public string Browser { get; } = browser;
        public GoogleGrantStore.Client? Original { get; } = original;
        public GoogleGrantStore.Client Client { get; } = client;
        public DateTimeOffset ExpiresUtc { get; } = expires;
        public string Verifier { get; } = RandomToken();
        public string Nonce { get; } = RandomToken();
        public string State { get; } = RandomToken();
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("id_token")] string? IdToken,
        string? Scope
    );

    public SessionDto Status(string csrf)
    {
        var client = grants.Settings();
        try
        {
            var grant = client == null ? null : grants.Read(client);
            var extra = occurrences.Settings();
            var connected = false;
            if (grant != null && extra != null)
            {
                try
                {
                    connected = occurrences.Read(extra) != null;
                }
                catch (Exception error)
                    when (error
                            is IOException
                                or UnauthorizedAccessException
                                or JsonException
                                or ApiErrorException
                    )
                {
                    // The optional read grant must not interrupt ordinary Tasks or Calendar access.
                }
            }
            return new SessionDto(
                client != null,
                grant != null,
                csrf,
                grant?.Email,
                extra != null,
                connected,
                grant?.AllowsMail == true
            );
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or JsonException or ApiErrorException)
        {
            // Provider configuration must never prevent opening the local workspace.
            return new SessionDto(client != null, false, csrf, null);
        }
    }

    public string Begin(GoogleClientRequestDto request, string browser)
    {
        Pending attempt;
        lock (gate)
        {
            var store = request.TaskOccurrences ? occurrences : grants;
            var original = store.Settings();
            var client = store.Resolve(request, original);
            if (!store.CanUse(client) || !request.TaskOccurrences && occurrences.Settings()?.Id == client.Id)
            {
                throw new ApiErrorException("google_occurrence_client_invalid");
            }
            var scopes = request.TaskOccurrences ? OccurrenceScopes : StandardScopes;
            attempt = new Pending(browser, store, scopes, original, client, clock.GetUtcNow().Add(Lifetime));
            Reset();
            pending = attempt;
            expiry = clock.CreateTimer(Expire, null, Lifetime, Timeout.InfiniteTimeSpan);
        }

        var challenge = WebEncoders.Base64UrlEncode(
            SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))
        );
        return QueryHelpers.AddQueryString(
            AuthorizeUrl,
            new Dictionary<string, string?>
            {
                ["client_id"] = attempt.Client.Id,
                ["redirect_uri"] = Redirect,
                ["response_type"] = "code",
                ["scope"] =
                    "openid email "
                    + string.Join(
                        " ",
                        attempt.Store == occurrences ? attempt.Scopes : [.. attempt.Scopes, .. MailScopes]
                    ),
                ["access_type"] = "offline",
                ["prompt"] = "consent select_account",
                ["state"] = attempt.State,
                ["nonce"] = attempt.Nonce,
                ["code_challenge_method"] = "S256",
                ["code_challenge"] = challenge,
            }
        );
    }

    public async Task<bool> Complete(string browser, string state, string code, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Pending attempt;
        long version;
        lock (gate)
        {
            attempt = pending ?? throw InvalidConsent();
            if (
                attempt.State != state
                || attempt.Browser != browser
                || attempt.ExpiresUtc <= clock.GetUtcNow()
            )
            {
                throw InvalidConsent();
            }
            // Consume the one-time verifier before any provider request.
            Reset();
            version = revision;
        }
        if (string.IsNullOrWhiteSpace(code) || code.Length > 4096)
        {
            throw InvalidConsent();
        }
        try
        {
            var grant = await Exchange(attempt.Client, attempt, code, ct);
            lock (gate)
            {
                // Never resurrect an authorization removed while the exchange was in progress.
                if (version != revision || attempt.ExpiresUtc <= clock.GetUtcNow())
                {
                    throw InvalidConsent();
                }
                attempt.Store.Save(attempt.Original, attempt.Client, grant, ct);
            }
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw InvalidConsent();
        }
    }

    public bool Disconnect()
    {
        try
        {
            lock (gate)
            {
                Reset();
                grants.Disconnect();
                occurrences.Disconnect();
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ApiErrorException("google_unavailable", 503);
        }
    }

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static ApiErrorException InvalidConsent() => new("google_consent_invalid");

    private void Expire(object? state)
    {
        lock (gate)
        {
            if (pending?.ExpiresUtc <= clock.GetUtcNow())
            {
                Reset();
            }
        }
    }

    private void Reset()
    {
        pending = null;
        expiry?.Dispose();
        expiry = null;
        revision++;
    }

    private async Task<GoogleCalendarGrant> Exchange(
        GoogleGrantStore.Client client,
        Pending attempt,
        string code,
        CancellationToken ct
    )
    {
        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["client_id"] = client.Id,
                ["client_secret"] = client.Secret,
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = attempt.Verifier,
                ["redirect_uri"] = Redirect,
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (
            result?.RefreshToken is not { Length: > 0 and <= 8192 }
            || result.IdToken is not { Length: > 0 and <= 16384 }
            || !string.Equals(result.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            || result.Scope == null
            || !attempt.Scopes.All(result.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains)
        )
        {
            throw ApiErrorException.Denied;
        }

        if (
            attempt.Store == occurrences
            && result
                .Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(scope =>
                    !OccurrenceScopes.Contains(scope)
                    && scope is not ("openid" or "email" or "https://www.googleapis.com/auth/userinfo.email")
                )
        )
        {
            throw ApiErrorException.Denied;
        }

        var subject = await identity.Verify(result.IdToken, client, attempt.Nonce, ct);
        var granted = result.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new GoogleCalendarGrant
        {
            ClientId = client.Id,
            Email = client.Owner,
            Subject = subject,
            RefreshToken = result.RefreshToken,
            Scopes =
                attempt.Store == occurrences
                    ? null
                    : [.. StandardScopes, .. MailScopes.Where(granted.Contains)],
        };
    }

    public void Dispose()
    {
        lock (gate)
        {
            Reset();
        }
        identity.Dispose();
        http.Dispose();
    }
}
