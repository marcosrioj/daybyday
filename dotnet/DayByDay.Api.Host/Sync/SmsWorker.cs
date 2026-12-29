using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Abstractions;

namespace DayByDay.Api.Host.Sync;

// Runs the work of text messages that is due: replies that arrived, reminders, messages to send and statuses to look up.
// It keeps nothing itself. What is due and who works on it is in the database, so a restart or a second worker loses and
// repeats nothing. A user's run holds a lease for that user, as a sync run does.
public sealed class SmsWorker(IServiceScopeFactory scopes, IUserWork work, ILogger<SmsWorker> logger)
    : BackgroundService
{
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);

    // The first tick and then one a minute also looks after the installation.
    private const int MaintainEvery = 12;
    private const int AtOnce = 4;

    public static IServiceCollection AddSms(IServiceCollection services) =>
        services.AddHostedService<SmsWorker>();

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
                var service = scope.ServiceProvider.GetRequiredService<ISmsWorkService>();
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
            logger.LogInformation("Text messages wait ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Text messages failed ({Reason}).", error.GetType().Name);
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
                await scope.ServiceProvider.GetRequiredService<ISmsWorkService>().Run(stop.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogInformation("Text messages paused for a restore.");
            }
        }
        catch (ApiErrorException error)
        {
            // A restore or a new key of this user. The next tick tries again.
            logger.LogInformation("Text messages wait ({Reason}).", error.Message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning("Text messages failed ({Reason}).", error.GetType().Name);
        }
    }
}
