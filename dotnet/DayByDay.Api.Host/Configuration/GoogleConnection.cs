using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleConnection(
    GoogleGrantStore grants,
    TimeProvider clock,
    HttpClient http,
    IUserDirectory? users = null,
    IGoogleGrantVault? vault = null
) : IGoogleConnection, IDisposable
{
    internal const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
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
    private readonly Dictionary<string, Pending> pending = [];
    private long revision;

    private sealed class Pending(
        string browser,
        string origin,
        GooglePurpose purpose,
        string destination,
        GoogleGrantStore store,
        string[] scopes,
        GoogleGrantStore.Client? original,
        GoogleGrantStore.Client client,
        DateTimeOffset expires
    )
    {
        public string Callback { get; } = origin + SessionCookies.Callback;
        public GooglePurpose Purpose { get; } = purpose;
        public string Destination { get; } = destination;
        public ITimer? Expiry { get; set; }
        public GoogleGrantStore Store { get; } = store;
        public string[] Scopes { get; } = scopes;
        public string Browser { get; } = browser;
        public GoogleGrantStore.Client? Original { get; } = original;
        public GoogleGrantStore.Client Client { get; } = client;
        public DateTimeOffset ExpiresUtc { get; } = expires;
        public Guid? UserId { get; init; }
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

    public SessionDto Status(string csrf, bool authenticated)
    {
        if (!authenticated)
        {
            // Anonymous visitors need only the entry mode. Never read grant contents here.
            return new SessionDto(!grants.CanSetUp(), false, csrf, null);
        }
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

    public string Begin(
        GoogleClientRequestDto request,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo,
        Guid? userId = null
    )
    {
        // A member connects only their own Calendar and Tasks, with the owner's Google client.
        var member = userId is { } who && !UserRoles.IsOwner(who);
        if (
            member
            && (
                purpose != GooglePurpose.Integration
                || request.TaskOccurrences
                || request.ClientId != null
                || request.ClientSecret != null
                || vault == null
            )
        )
        {
            throw new ApiErrorException("owner_only", 403);
        }
        // The origin comes from the approved host listener, never from an OAuth parameter.
        if (
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0
            || origin != uri.GetLeftPart(UriPartial.Authority)
            || string.IsNullOrEmpty(browser)
        )
        {
            throw InvalidConsent();
        }

        Pending attempt;
        lock (gate)
        {
            if (pending.Count >= 256)
            {
                throw new ApiErrorException("rate_limit", 429);
            }
            if (purpose == GooglePurpose.Setup && !grants.CanSetUp())
            {
                throw new ApiErrorException("google_setup_invalid", 401);
            }
            if (
                purpose != GooglePurpose.Integration && request.TaskOccurrences
                || purpose == GooglePurpose.Login
                    && (request.ClientId != null || request.ClientSecret != null)
            )
            {
                throw new ApiErrorException("google_setup_invalid");
            }
            var destination = purpose switch
            {
                GooglePurpose.Setup when returnTo == null => "/#/today",
                GooglePurpose.Login => LoginDestination(returnTo),
                GooglePurpose.Integration when returnTo == null => "/?google=connected",
                _ => throw InvalidConsent(),
            };
            var store = request.TaskOccurrences ? occurrences : grants;
            var original = store.Settings();
            var client = store.Resolve(request, original);
            if (
                purpose != GooglePurpose.Login
                && (
                    !store.CanUse(client)
                    || !request.TaskOccurrences && occurrences.Settings()?.Id == client.Id
                )
            )
            {
                throw new ApiErrorException("google_occurrence_client_invalid");
            }
            var scopes = request.TaskOccurrences ? OccurrenceScopes : StandardScopes;
            attempt = new Pending(
                browser,
                origin,
                purpose,
                destination,
                store,
                scopes,
                original,
                client,
                clock.GetUtcNow().Add(Lifetime)
            )
            {
                UserId = member ? userId : null,
            };
            pending.Add(attempt.State, attempt);
            attempt.Expiry = clock.CreateTimer(Expire, attempt.State, Lifetime, Timeout.InfiniteTimeSpan);
        }

        var query = new Dictionary<string, string?>
        {
            ["client_id"] = attempt.Client.Id,
            ["redirect_uri"] = attempt.Callback,
            ["response_type"] = "code",
            ["scope"] = "openid email",
            ["state"] = attempt.State,
            ["nonce"] = attempt.Nonce,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(
                SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))
            ),
        };
        if (purpose != GooglePurpose.Login)
        {
            query["scope"] +=
                " "
                + string.Join(
                    " ",
                    attempt.Store == occurrences ? attempt.Scopes : [.. attempt.Scopes, .. MailScopes]
                );
            query["access_type"] = "offline";
            query["prompt"] = "consent select_account";
        }
        return QueryHelpers.AddQueryString(AuthorizeUrl, query);
    }

    private static string LoginDestination(string? value)
    {
        if (value == null)
        {
            return "/#/today";
        }

        if (
            value.Length > 4096
            || !value.StartsWith("/#/", StringComparison.Ordinal)
            || value.Any(c => c is < '!' or > '~')
            || Uri.UnescapeDataString(value).Any(c => c == '\\' || char.IsControl(c))
            || value[3..].Split(['/', '?'], 2)[0]
                is not (
                    "today"
                    or "inbox"
                    or "tasks"
                    or "calendar"
                    or "questions"
                    or "tags"
                    or "activity"
                    or "settings"
                )
        )
        {
            throw new ApiErrorException("invalid_input", 400);
        }
        return value;
    }

    public async Task<string> Complete(
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    ) => (await CompleteSignIn(browser, origin, state, code, ct)).Destination;

    public async Task<GoogleCompletion> CompleteSignIn(
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Pending attempt;
        long version;
        lock (gate)
        {
            if (
                !pending.TryGetValue(state, out var current)
                || current.Browser != browser
                || current.Callback != origin + SessionCookies.Callback
                || current.ExpiresUtc <= clock.GetUtcNow()
            )
            {
                throw InvalidConsent();
            }
            // Consume only this browser's attempt, before contacting Google.
            pending.Remove(state);
            current.Expiry?.Dispose();
            attempt = current;
            version = revision;
        }
        if (
            string.IsNullOrWhiteSpace(code)
            || code.Length > 4096
            || attempt.Purpose == GooglePurpose.Setup && !grants.CanSetUp()
            || attempt.Purpose == GooglePurpose.Login && grants.Settings() != attempt.Client
        )
        {
            throw InvalidConsent();
        }
        try
        {
            var (subject, email, grant) = await Exchange(attempt.Client, attempt, code, ct);
            var owner = string.Equals(email, attempt.Client.Owner, StringComparison.OrdinalIgnoreCase);
            if (attempt.UserId is { } member)
            {
                // The Google account must be the one this member signed in with.
                if (users == null || vault == null || !await users.OwnsSubject(member, subject, ct))
                {
                    throw InvalidConsent();
                }
            }
            lock (gate)
            {
                ct.ThrowIfCancellationRequested();
                if (
                    version != revision && attempt.Purpose != GooglePurpose.Login
                    || attempt.ExpiresUtc <= clock.GetUtcNow()
                )
                {
                    throw InvalidConsent();
                }
                if (attempt.Purpose == GooglePurpose.Login)
                {
                    // Only the owner is checked against the installation's confirmed subject.
                    if (owner)
                    {
                        grants.SignIn(attempt.Client, subject);
                    }
                }
                else if (attempt.Purpose == GooglePurpose.Setup)
                {
                    grants.SetUp(attempt.Client, grant!, ct);
                }
                else if (attempt.UserId == null)
                {
                    attempt.Store.Save(attempt.Original, attempt.Client, grant!, ct);
                }
            }
            if (attempt.UserId is { } saved && attempt.Purpose == GooglePurpose.Integration)
            {
                await vault!.Save(saved, grant!, ct);
            }
            Guid? user = null;
            if (attempt.Purpose is GooglePurpose.Login or GooglePurpose.Setup)
            {
                // First-use setup proves the owner's email, so it always names the owner.
                user =
                    users == null
                        ? OwnerUser.OwnerId
                        : await users.SignIn(
                            subject,
                            email,
                            owner || attempt.Purpose == GooglePurpose.Setup,
                            ct
                        );
            }
            return new GoogleCompletion(attempt.Destination, user);
        }
        catch (ApiErrorException error) when (error.Message is "signup_full" or "signup_limited")
        {
            // The person is told why a new account was refused. Nothing else about the attempt is revealed.
            throw;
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
                Reset(keepLogins: true);
                grants.Disconnect();
                occurrences.Disconnect();
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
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
            if (state is string key && pending.Remove(key, out var expired))
            {
                expired.Expiry?.Dispose();
            }
        }
    }

    private void Reset(bool keepLogins = false)
    {
        foreach (var attempt in pending.Values)
        {
            if (keepLogins && attempt.Purpose == GooglePurpose.Login)
            {
                continue;
            }
            attempt.Expiry?.Dispose();
            pending.Remove(attempt.State);
        }
        revision++;
    }

    private async Task<(string Subject, string Email, GoogleCalendarGrant? Grant)> Exchange(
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
                ["redirect_uri"] = attempt.Callback,
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (
            result?.IdToken is not { Length: > 0 and <= 16384 }
            || !string.Equals(result.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }
        // Member sign-in is open only while DAY_SIGNUP is on. The Google client and its integrations stay the owner's.
        var (subject, email) = await identity.Verify(
            result.IdToken,
            client,
            attempt.Nonce,
            ct,
            allowOthers: attempt.Purpose == GooglePurpose.Login && users?.SignupOpen == true
                || attempt.UserId != null
        );
        if (attempt.Purpose == GooglePurpose.Login)
        {
            return (subject, email, null);
        }
        if (
            result.RefreshToken is not { Length: > 0 and <= 8192 }
            || string.IsNullOrWhiteSpace(result.RefreshToken)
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

        var granted = result.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var grant = new GoogleCalendarGrant
        {
            ClientId = client.Id,
            Email = attempt.UserId == null ? client.Owner : email,
            Subject = subject,
            RefreshToken = result.RefreshToken,
            Scopes =
                attempt.Store == occurrences
                    ? null
                    : [.. StandardScopes, .. MailScopes.Where(granted.Contains)],
        };
        return (subject, email, grant);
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
