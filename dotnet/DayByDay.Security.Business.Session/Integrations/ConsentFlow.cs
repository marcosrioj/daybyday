using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;

namespace DayByDay.Security.Business.Session.Integrations;

// Where to send the browser next, and who signed in when it was a sign-in.
public sealed record ConsentResult(string Destination, Guid? UserId);

// Signing in and connecting an account, for every provider. An attempt lives for five minutes, belongs to one browser
// and is used once. Attempts are kept in this process, so a restart ends the open ones.
public sealed class ConsentFlow(
    AccountProviders providers,
    TimeProvider clock,
    IUserDirectory users,
    IIntegrationVault vault
) : IDisposable
{
    public const string Connected = "/?integration=connected";
    private const int MaxOpen = 4096;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly Lock gate = new();
    private readonly Dictionary<string, Pending> open = [];
    private readonly HashSet<Pending> finishing = [];

    private sealed class Pending
    {
        public required IAccountProvider Provider { get; init; }
        public required ConsentAttempt Attempt { get; init; }
        public required string Browser { get; init; }
        public required string Destination { get; init; }
        public required DateTimeOffset ExpiresUtc { get; init; }
        public Guid? UserId { get; init; }
        public ITimer? Expiry { get; set; }
        public bool Cancelled { get; set; }
    }

    // Returns the provider's consent page. UserId is who connects an account. A sign-in has none, because it has yet to
    // learn who the person is.
    public string Begin(
        string providerId,
        ConsentPurpose purpose,
        string browser,
        string origin,
        string? returnTo,
        Guid? userId
    )
    {
        var provider = providers.Require(providerId, purpose);
        // The origin comes from the approved host listener, never from an OAuth parameter.
        if (
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0
            || origin != uri.GetLeftPart(UriPartial.Authority)
            || string.IsNullOrEmpty(browser)
            || purpose == ConsentPurpose.Connect && userId == null
        )
        {
            throw Invalid();
        }
        var pending = new Pending
        {
            Provider = provider,
            Attempt = new(
                purpose,
                origin + SessionCookies.CallbackPath(provider.Id),
                RandomToken(),
                RandomToken(),
                RandomToken()
            ),
            Browser = browser,
            Destination = purpose == ConsentPurpose.SignIn ? SignInDestination(returnTo) : Connected,
            ExpiresUtc = clock.GetUtcNow().Add(Lifetime),
            UserId = purpose == ConsentPurpose.Connect ? userId : null,
        };
        lock (gate)
        {
            if (open.Count >= MaxOpen)
            {
                throw new ApiErrorException("rate_limit", 429);
            }
            open.Add(pending.Attempt.State, pending);
            pending.Expiry = clock.CreateTimer(
                Expire,
                pending.Attempt.State,
                Lifetime,
                Timeout.InfiniteTimeSpan
            );
        }
        return provider.Authorize(pending.Attempt);
    }

    public async Task<ConsentResult> Complete(
        string providerId,
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Pending pending;
        lock (gate)
        {
            if (
                !open.TryGetValue(state, out var current)
                || current.Browser != browser
                || current.Provider.Id != providerId
                || current.Attempt.Callback != origin + SessionCookies.CallbackPath(providerId)
                || current.ExpiresUtc <= clock.GetUtcNow()
            )
            {
                throw Invalid();
            }
            // Consume only this browser's attempt, before contacting the provider.
            open.Remove(state);
            current.Expiry?.Dispose();
            finishing.Add(current);
            pending = current;
        }
        try
        {
            if (string.IsNullOrWhiteSpace(code) || code.Length > 4096)
            {
                throw Invalid();
            }
            var account = await pending.Provider.Exchange(pending.Attempt, code, ct);
            lock (gate)
            {
                ct.ThrowIfCancellationRequested();
                if (pending.Cancelled || pending.ExpiresUtc <= clock.GetUtcNow())
                {
                    throw Invalid();
                }
            }
            if (pending.UserId is not { } user)
            {
                var signedIn = await users.SignIn(providerId, account.Subject, account.Email, ct);
                return new(pending.Destination, signedIn);
            }
            await vault.Save(user, account.Grant ?? throw Invalid(), ct);
            return new(pending.Destination, null);
        }
        catch (ApiErrorException error)
            when (error.Message is "signup_full" or "signup_limited" or "integration_in_use")
        {
            // The person is told why. Nothing else about the attempt is revealed.
            throw;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw Invalid();
        }
        finally
        {
            lock (gate)
            {
                finishing.Remove(pending);
            }
        }
    }

    // Ends the user's open attempts at a provider, so one begun before a disconnect cannot finish after it.
    public void Cancel(Guid userId, string providerId)
    {
        lock (gate)
        {
            foreach (var pending in open.Values.Concat(finishing).Where(Mine).ToArray())
            {
                pending.Cancelled = true;
                pending.Expiry?.Dispose();
                open.Remove(pending.Attempt.State);
            }
        }
        bool Mine(Pending item) => item.UserId == userId && item.Provider.Id == providerId;
    }

    // The page to open after signing in: one of the app's own, or Today.
    private static string SignInDestination(string? value)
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

    private void Expire(object? state)
    {
        lock (gate)
        {
            if (state is string key && open.Remove(key, out var expired))
            {
                expired.Expiry?.Dispose();
            }
        }
    }

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static ApiErrorException Invalid() => new("consent_invalid");

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var pending in open.Values)
            {
                pending.Expiry?.Dispose();
            }
            open.Clear();
        }
    }
}
