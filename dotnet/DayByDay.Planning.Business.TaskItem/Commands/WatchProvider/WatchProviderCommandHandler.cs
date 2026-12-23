using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.WatchProvider;

// Keeps one channel open on which the provider says that the calendar changed. Without a public address the sync polls.
internal sealed class WatchProviderCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<WatchProviderCommand, string?>
{
    public async Task<string?> Handle(WatchProviderCommand command, CancellationToken ct)
    {
        if (options.WebhookUrl is not { } address || string.IsNullOrWhiteSpace(address))
        {
            return null;
        }
        var provider = command.Provider;
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var live = await db
            .SyncChannels.Where(row => row.UserId == user.UserId && row.Provider == provider.Id)
            .OrderByDescending(row => row.ExpiresUtc)
            .ToArrayAsync(ct);
        // Renew a day before it ends, so no change falls between two channels.
        if (live.Any(row => row.ExpiresUtc > now + TimeSpan.FromDays(1)))
        {
            return null;
        }
        var id = Guid.NewGuid();
        var token = Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_');
        try
        {
            var channel = await provider.Watch(id, address, token, ct);
            db.SyncChannels.Add(
                new()
                {
                    Id = id,
                    UserId = user.UserId,
                    Provider = provider.Id,
                    ResourceId = channel.ResourceId,
                    TokenHash = SyncRules.TokenHash(token),
                    ExpiresUtc = channel.Expires,
                    CreatedUtc = now,
                }
            );
            foreach (var old in live)
            {
                try
                {
                    await provider.StopChannel(old.Id, old.ResourceId, ct);
                }
                catch (ApiErrorException)
                {
                    // An old channel that cannot be stopped expires by itself.
                }
                db.SyncChannels.Remove(old);
            }
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (ApiErrorException error)
        {
            return error.Message;
        }
    }
}
