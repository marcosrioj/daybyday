using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;

namespace DayByDay.Api.Host.Sync;

// The only background worker. It exists for the optional Google sync and is on by default and does nothing until Google is connected. DAY_SYNC=0 turns it off.
// Each tick it asks the sync service for a run that is due (a poll, a calendar notification or a retry). A run holds
// a request lease on the backup gate, so a restore never starts under a sync and a sync never starts under a restore.
public sealed class SyncWorker(
    IServiceScopeFactory scopes,
    BackupGate gate,
    SyncOptions options,
    ILogger<SyncWorker> logger
) : BackgroundService
{
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    // The sync is on unless DAY_SYNC is 0 or false. DAY_SYNC_WEBHOOK is the public HTTPS address of the calendar notification route,
    // and DAY_SYNC_POLL_MINUTES (1 to 1,440, default 15) is how often Google is read when nothing arrives.
    public static IServiceCollection AddSync(IServiceCollection services, IConfiguration configuration)
    {
        var enabled = configuration["DAY_SYNC"] is not ("0" or "false" or "False");
        var webhook = configuration["DAY_SYNC_WEBHOOK"];
        if (
            !string.IsNullOrEmpty(webhook)
            && (
                !Uri.TryCreate(webhook, UriKind.Absolute, out var address)
                || address.Scheme != Uri.UriSchemeHttps
                || address.AbsolutePath != SyncPush.Path
                || address.Query != ""
            )
        )
        {
            throw new InvalidOperationException(
                $"DAY_SYNC_WEBHOOK must be an https address ending in {SyncPush.Path}."
            );
        }
        var poll = int.TryParse(configuration["DAY_SYNC_POLL_MINUTES"], out var minutes) ? minutes : 15;
        services.AddSingleton(
            new SyncOptions
            {
                Enabled = enabled,
                WebhookUrl = string.IsNullOrEmpty(webhook) ? null : webhook,
                PollInterval = TimeSpan.FromMinutes(Math.Clamp(poll, 1, 24 * 60)),
            }
        );
        return services.AddHostedService<SyncWorker>();
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        if (!options.Enabled)
        {
            return;
        }
        using var timer = new PeriodicTimer(Tick);
        do
        {
            await Once(stopping);
        } while (await timer.WaitForNextTickAsync(stopping).ConfigureAwait(false));
    }

    internal async Task Once(CancellationToken ct)
    {
        Guid[] members;
        try
        {
            using var lease = gate.EnterRequest();
            // The owner first, then each member who connected Google. One failing account never stops the others.
            await Run(null, ct);
            using var scope = scopes.CreateScope();
            members = await scope.ServiceProvider.GetRequiredService<IGoogleGrantVault>().Users(ct);
            foreach (var member in members)
            {
                await Run(member, ct);
            }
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
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<ActingUser>().Id = member;
            await scope.ServiceProvider.GetRequiredService<IPlanningSyncService>().Run(true, ct);
        }
        catch (ApiErrorException error)
        {
            // A Google sign-in that expired or a provider outage. The next tick tries again.
            logger.LogInformation("Google sync waits ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Google sync failed ({Reason}).", error.GetType().Name);
        }
    }
}
