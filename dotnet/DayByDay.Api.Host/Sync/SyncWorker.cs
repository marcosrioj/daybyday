using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Sync;

// The only background worker. It exists for the optional Google sync and is on by default and does nothing until Google is connected. DAY_SYNC=0 turns it off.
// Each tick it asks the sync service for a run that is due (a poll, a calendar notification or a retry). A user's run
// holds a lease for that user, so a restore of that user waits for it (the run stops at its next step) and a run never
// starts under a restore. Other users keep syncing while one is restored.
public sealed class SyncWorker(
    IServiceScopeFactory scopes,
    IUserWork work,
    SyncOptions options,
    ILogger<SyncWorker> logger
) : BackgroundService
{
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    // The owner sets DAY_SYNC, DAY_SYNC_WEBHOOK, DAY_SYNC_POLL_MINUTES and DAY_SYNC_PARALLEL in Admin. The options read them
    // every time, so the worker starts, stops and resizes at its next tick without a restart.
    public static IServiceCollection AddSync(IServiceCollection services) =>
        services.AddHostedService<SyncWorker>();

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(Tick);
        do
        {
            await Once(stopping);
        } while (await timer.WaitForNextTickAsync(stopping).ConfigureAwait(false));
    }

    internal async Task Once(CancellationToken ct)
    {
        // The owner can turn the sync off and on in Admin, so each tick checks.
        if (!options.Enabled)
        {
            return;
        }
        try
        {
            // The owner first (null), then each member who connected Google, up to Parallel at the same time. Each
            // user runs in a scope of their own, and one failing account never stops the others.
            var users = new List<Guid?> { null };
            try
            {
                using var scope = scopes.CreateScope();
                users.AddRange(
                    (await scope.ServiceProvider.GetRequiredService<IGoogleGrantVault>().Users(ct))
                        .Where(user => !UserRoles.IsOwner(user))
                        .Select(member => (Guid?)member)
                );
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogWarning("Google sync could not list the members ({Reason}).", error.GetType().Name);
            }
            await Parallel.ForEachAsync(
                users,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Max(1, options.Parallel),
                    CancellationToken = ct,
                },
                async (member, token) => await Run(member, token)
            );
        }
        catch (ApiErrorException error)
        {
            // A restore in progress or a database outage. The next tick tries again.
            logger.LogInformation("Google sync waits ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Google sync failed ({Reason}).", error.GetType().Name);
        }
    }

    private async Task Run(Guid? member, CancellationToken ct)
    {
        try
        {
            // A user who is being restored is left for the next tick, and a run that a restore begins under stops here.
            using var lease = work.Enter(member ?? OwnerUser.OwnerId);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lease.Paused);
            try
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetRequiredService<ActingUser>().Id = member;
                await scope.ServiceProvider.GetRequiredService<IPlanningSyncService>().Run(true, stop.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogInformation("Google sync paused for a restore.");
            }
        }
        catch (ApiErrorException error)
        {
            // A restore of this user, a Google sign-in that expired or a provider outage. The next tick tries again.
            logger.LogInformation("Google sync waits ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Google sync failed ({Reason}).", error.GetType().Name);
        }
    }
}
