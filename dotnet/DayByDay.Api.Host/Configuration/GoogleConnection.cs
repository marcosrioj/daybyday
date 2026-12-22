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
    GoogleClients clients,
    TimeProvider clock,
    HttpClient http,
    IUserDirectory users,
    IGoogleGrantVault vault
) : IGoogleConnection, IDisposable
{
    internal const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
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
        bool schedule,
        string[] scopes,
        GoogleClient client,
        DateTimeOffset expires
    )
    {
        public string Callback { get; } = origin + SessionCookies.Callback;
        public GooglePurpose Purpose { get; } = purpose;
        public string Destination { get; } = destination;
        public ITimer? Expiry { get; set; }
        public bool Schedule { get; } = schedule;
        public string[] Scopes { get; } = scopes;
        public string Browser { get; } = browser;
        public GoogleClient Client { get; } = client;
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

    // The host either has a Google client or it has not. Grants are read for the signed-in user by the caller.
    public SessionDto Status(string csrf, bool authenticated) =>
        new(
            clients.Standard != null,
            false,
            csrf,
            null,
            OccurrencesConfigured: authenticated && clients.Schedule != null
        );

    public string Begin(
        GoogleConnectRequestDto request,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo,
        Guid? userId = null
    )
    {
        var who = userId ?? OwnerUser.OwnerId;
        // A member connects only their own Calendar and Tasks. The schedule consent is the owner's.
        if (!UserRoles.IsOwner(who) && (purpose != GooglePurpose.Integration || request.TaskOccurrences))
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
        if (purpose == GooglePurpose.Login && request.TaskOccurrences)
        {
            throw new ApiErrorException("google_setup_invalid");
        }
        var client = (request.TaskOccurrences ? clients.Schedule : clients.Standard)
            ?? throw new ApiErrorException(
                request.TaskOccurrences ? "google_occurrence_client_invalid" : "google_setup_invalid"
            );
        // The schedule consent adds to the owner's Google grant, so it needs one first.
        if (request.TaskOccurrences && vault.Peek(OwnerUser.OwnerId) == null)
        {
            throw new ApiErrorException("google_occurrence_client_invalid");
        }

        Pending attempt;
        lock (gate)
        {
            if (pending.Count >= 256)
            {
                throw new ApiErrorException("rate_limit", 429);
            }
            var destination = purpose switch
            {
                GooglePurpose.Login => LoginDestination(returnTo),
                GooglePurpose.Integration when returnTo == null => "/?google=connected",
                _ => throw InvalidConsent(),
            };
            var scopes = request.TaskOccurrences ? OccurrenceScopes : StandardScopes;
            attempt = new Pending(
                browser,
                origin,
                purpose,
                destination,
                request.TaskOccurrences,
                scopes,
                client,
                clock.GetUtcNow().Add(Lifetime)
            )
            {
                UserId = purpose == GooglePurpose.Integration ? who : null,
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
                + string.Join(" ", attempt.Schedule ? attempt.Scopes : [.. attempt.Scopes, .. MailScopes]);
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
        if (string.IsNullOrWhiteSpace(code) || code.Length > 4096)
        {
            throw InvalidConsent();
        }
        try
        {
            var (subject, email, grant) = await Exchange(attempt.Client, attempt, code, ct);
            var owner = string.Equals(email, attempt.Client.Owner, StringComparison.OrdinalIgnoreCase);
            Guid? signedIn = null;
            if (attempt.Purpose == GooglePurpose.Integration)
            {
                // The Google account must be the one this user signed in with. For the owner that is the subject
                // the first sign-in pinned.
                if (!await users.OwnsSubject(attempt.UserId!.Value, subject, ct))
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
            }
            if (attempt.Purpose == GooglePurpose.Login)
            {
                // A sign-in always names its user. Only the owner's address becomes the owner.
                signedIn = await users.SignIn(subject, email, owner, ct);
            }
            else
            {
                await Save(attempt, grant!, subject, ct);
            }
            return new GoogleCompletion(attempt.Destination, signedIn);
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

    // Keeps one grant for each user. The owner's schedule grant lives inside the owner's grant and is carried across a
    // reconnect, and it can only be added by the same Google account.
    private async Task Save(Pending attempt, GoogleCalendarGrant grant, string subject, CancellationToken ct)
    {
        var user = attempt.UserId!.Value;
        var existing = await ReadOrNull(user, ct);
        if (attempt.Schedule)
        {
            if (existing == null || existing.Subject != subject)
            {
                throw InvalidConsent();
            }
            await vault.Save(
                user,
                grant: new GoogleCalendarGrant
                {
                    Email = existing.Email,
                    Subject = existing.Subject,
                    ClientId = existing.ClientId,
                    RefreshToken = existing.RefreshToken,
                    Scopes = existing.Scopes,
                    Schedule = new GoogleScheduleGrant(grant.ClientId, grant.RefreshToken),
                },
                ct
            );
            return;
        }
        if (existing != null && existing.Subject != subject)
        {
            // Another Google account may not replace this user's grant. Disconnect first to change account.
            throw InvalidConsent();
        }
        await vault.Save(
            user,
            new GoogleCalendarGrant
            {
                Email = grant.Email,
                Subject = grant.Subject,
                ClientId = grant.ClientId,
                RefreshToken = grant.RefreshToken,
                Scopes = grant.Scopes,
                Schedule = existing?.Schedule,
            },
            ct
        );
    }

    private async Task<GoogleCalendarGrant?> ReadOrNull(Guid user, CancellationToken ct)
    {
        try
        {
            return await vault.Get(user, ct);
        }
        catch (ApiErrorException error) when (error.Message == "google_reconnect")
        {
            // A grant that cannot be opened is replaced by the one the user is making now.
            return null;
        }
    }

    public void CancelPending()
    {
        lock (gate)
        {
            Reset(keepLogins: true);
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
        GoogleClient client,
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
        // Member sign-in is open only while DAY_SIGNUP is on. The Google client stays the owner's.
        var (subject, email) = await identity.Verify(
            result.IdToken,
            client,
            attempt.Nonce,
            ct,
            allowOthers: attempt.Purpose == GooglePurpose.Login && users.SignupOpen
                || attempt.UserId is { } who && !UserRoles.IsOwner(who)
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
            attempt.Schedule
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
            Email =
                attempt.UserId is { } integrating && UserRoles.IsOwner(integrating) ? client.Owner : email,
            Subject = subject,
            RefreshToken = result.RefreshToken,
            Scopes = attempt.Schedule ? null : [.. StandardScopes, .. MailScopes.Where(granted.Contains)],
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
