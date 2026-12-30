using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Sync;

// Runs the work of messages that is due: what arrived by text message or email, reminders, messages to send, their states to
// look up and mailboxes to read. It keeps nothing itself. What is due and who works on it is in the database, so a restart
// or a second worker loses and repeats nothing. A user's run holds a lease for that user, as a sync run does.
public sealed class MessageWorker(IServiceScopeFactory scopes, IUserWork work, ILogger<MessageWorker> logger)
    : BackgroundService
{
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);

    // The first tick and then one a minute also looks after the installation.
    private const int MaintainEvery = 12;
    private const int AtOnce = 4;

    public static IServiceCollection AddMessages(IServiceCollection services) =>
        services.AddHostedService<MessageWorker>();

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(Tick);
        var tick = 0;
        do
        {
            await Once(tick == 0, stopping);
            tick = (tick + 1) % MaintainEvery;
        } while (await timer.WaitForNextTickAsync(stopping).ConfigureAwait(false));
    }

    internal async Task Once(bool maintain, CancellationToken ct)
    {
        try
        {
            Guid[] users;
            using (var scope = scopes.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IMessageWorkService>();
                if (maintain)
                {
                    await service.Maintain(ct);
                }
                users = await service.Users(maintain, ct);
            }
            // One failing user never stops the others.
            await Parallel.ForEachAsync(
                users,
                new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = ct },
                async (user, token) => await Run(user, token)
            );
        }
        catch (ApiErrorException error)
        {
            logger.LogInformation("Messages wait ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Messages failed ({Reason}).", error.GetType().Name);
        }
    }

    private async Task Run(Guid user, CancellationToken ct)
    {
        try
        {
            using var lease = work.Enter(user);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lease.Paused);
            try
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
                await scope.ServiceProvider.GetRequiredService<IMessageWorkService>().Run(stop.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogInformation("Messages paused for a restore.");
            }
        }
        catch (ApiErrorException error)
        {
            // A restore or a new key of this user. The next tick tries again.
            logger.LogInformation("Messages wait ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Messages failed ({Reason}).", error.GetType().Name);
        }
    }
}
