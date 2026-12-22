using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Sync;

// The only background worker. It syncs the tasks and events of every user who connected an account. ENV_SYNC=0 turns
// it off.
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

    // An admin sets ENV_SYNC, ENV_SYNC_WEBHOOK, ENV_SYNC_POLL_MINUTES and ENV_SYNC_PARALLEL in Admin. The options read them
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
        // An admin can turn the sync off and on in Admin, so each tick checks.
        if (!options.Enabled)
        {
            return;
        }
        try
        {
            // Every user who connected an account, up to Parallel at the same time. Each user runs in a scope of their
            // own, and one failing account never stops the others.
            Guid[] users;
            using (var scope = scopes.CreateScope())
            {
                users = await scope.ServiceProvider.GetRequiredService<IIntegrationVault>().Users(ct);
            }
            await Parallel.ForEachAsync(
                users,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Max(1, options.Parallel),
                    CancellationToken = ct,
                },
                async (user, token) => await Run(user, token)
            );
        }
        catch (ApiErrorException error)
        {
            // A restore in progress or a database outage. The next tick tries again.
            logger.LogInformation("Sync waits ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Sync failed ({Reason}).", error.GetType().Name);
        }
    }

    private async Task Run(Guid user, CancellationToken ct)
    {
        try
        {
            // A user who is being restored is left for the next tick, and a run that a restore begins under stops here.
            using var lease = work.Enter(user);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lease.Paused);
            try
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
                await scope.ServiceProvider.GetRequiredService<IPlanningSyncService>().Run(true, stop.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogInformation("Sync paused for a restore.");
            }
        }
        catch (ApiErrorException error)
        {
            // A restore of this user, an account to connect again or a provider outage. The next tick tries again.
            logger.LogInformation("Sync waits ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Sync failed ({Reason}).", error.GetType().Name);
        }
    }
}
