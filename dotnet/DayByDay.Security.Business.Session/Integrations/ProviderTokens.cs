using System.Collections.Concurrent;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;

namespace DayByDay.Security.Business.Session.Integrations;

// Access tokens for each user's connected accounts. The refresh token comes from the encrypted vault. A token is kept
// in memory until just before it expires. One refresh runs at a time for each account, and accounts never wait for each
// other.
public sealed class ProviderTokens(IIntegrationVault vault, AccountProviders providers, TimeProvider clock)
{
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(90);
    private readonly ConcurrentDictionary<(Guid User, string Provider), Entry> cache = new();

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public string? Refresh { get; set; }
        public string? Token { get; set; }
        public DateTimeOffset RefreshAt { get; set; }
    }

    // Null when the user has not connected this provider, or connected it to a client the host no longer uses.
    public async ValueTask<string?> Get(Guid userId, string providerId, CancellationToken ct)
    {
        if (providers.Find(providerId) is not { Configured: true } provider)
        {
            return null;
        }
        var key = (userId, providerId);
        var grant = await vault.Get(userId, providerId, ct);
        if (grant == null)
        {
            cache.TryRemove(key, out _);
            return null;
        }
        var entry = cache.GetOrAdd(key, _ => new Entry());
        await entry.Gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (entry.Refresh == grant.RefreshToken && entry.Token != null && now < entry.RefreshAt)
            {
                return entry.Token;
            }
            entry.Token = null;
            var token = await provider.Refresh(grant, ct);
            if (token == null)
            {
                return null;
            }
            entry.Refresh = grant.RefreshToken;
            entry.RefreshAt = now + (token.Lifetime > Margin ? token.Lifetime - Margin : TimeSpan.Zero);
            entry.Token = token.Value;
            return token.Value;
        }
        catch (Exception error)
            when (error is HttpRequestException or IOException or UnauthorizedAccessException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new ApiErrorException("provider_unavailable", 503);
        }
        finally
        {
            entry.Gate.Release();
        }
    }
}
