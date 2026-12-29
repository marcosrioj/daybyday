using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Commands.ApplySmsReceipt;
using DayByDay.Sms.Business.Message.Commands.CheckSmsAttempt;
using DayByDay.Sms.Business.Message.Commands.DispatchSms;
using DayByDay.Sms.Business.Message.Commands.PlanSmsReminder;
using DayByDay.Sms.Business.Message.Commands.PurgeSms;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DayByDay.Sms.Business.Message.Commands.RunSms;

// The replies come first, because one of them can stop what waits to be sent. A step that fails is tried again later and
// holds nothing else back. The steps act as the user, through the text message channel.
internal sealed class RunSmsCommandHandler(
    SmsStore store,
    IServiceScopeFactory scopes,
    ILogger<RunSmsCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<RunSmsCommand, bool>
{
    // What one run does of each kind. The next run goes on.
    private const int Batch = 50;

    // OpenAI can take its time over a text. After this long the reminders and messages that are due have their turn again.
    private static readonly TimeSpan Reading = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(5);

    public async Task<bool> Handle(RunSmsCommand command, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var acting = scope.ServiceProvider.GetRequiredService<ActingUser>();
        acting.Id = store.UserId;
        acting.Source = SmsHistory.Source;
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        await using var db = await store.Open(ct);
        var worked = false;

        var receipts = await db
            .Receipts.Where(row =>
                row.State == ReceiptEntry.Waiting && row.NextAttemptUtc <= clock.GetUtcNow()
            )
            .OrderBy(row => row.CreatedUtc)
            .Select(row => new { row.Id, row.Attempts })
            .Take(Batch)
            .ToArrayAsync(ct);
        var started = clock.GetUtcNow();
        foreach (var receipt in receipts)
        {
            if (clock.GetUtcNow() - started > Reading)
            {
                break;
            }
            if (!await Try(sender, new ApplySmsReceiptCommand(receipt.Id), ct))
            {
                var next = clock.GetUtcNow() + RetryRules.AfterFailure(receipt.Attempts);
                await db
                    .Receipts.Where(row => row.Id == receipt.Id && row.State == ReceiptEntry.Waiting)
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(row => row.Attempts, row => row.Attempts + 1)
                                .SetProperty(row => row.NextAttemptUtc, next),
                        ct
                    );
            }
            worked = true;
        }

        var reminders = await db
            .Reminders.Where(row => row.State == ReminderEntry.Active && row.CheckUtc <= clock.GetUtcNow())
            .OrderBy(row => row.CheckUtc)
            .Select(row => row.Id)
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var id in reminders)
        {
            if (!await Try(sender, new PlanSmsReminderCommand(id), ct))
            {
                var next = clock.GetUtcNow() + Later;
                await db
                    .Reminders.Where(row => row.Id == id)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, next), ct);
            }
            worked = true;
        }

        var orders = await db
            .Dispatches.Where(row =>
                row.NotBeforeUtc <= clock.GetUtcNow()
                && (
                    row.State == DispatchEntry.Queued
                    || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < clock.GetUtcNow())
                )
            )
            .OrderBy(row => row.NotBeforeUtc)
            .Select(row => row.Id)
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var id in orders)
        {
            // One that fails keeps its claim, which ends by itself.
            await Try(sender, new DispatchSmsCommand(id), ct);
            worked = true;
        }

        var attempts = await db
            .Attempts.Where(row => row.NextCheckUtc <= clock.GetUtcNow())
            .OrderBy(row => row.NextCheckUtc)
            .Select(row => row.Id)
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var id in attempts)
        {
            // The next look is planned before each one, so a failure needs nothing more.
            await Try(sender, new CheckSmsAttemptCommand(id), ct);
            worked = true;
        }
        await Try(sender, new PurgeSmsCommand(), ct);
        return worked;
    }

    // The log names the step and the kind of failure. It never holds a text or a phone.
    private async Task<bool> Try(ISender sender, IRequest<bool> step, CancellationToken ct)
    {
        try
        {
            await sender.Send(step, ct);
            return true;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "A text message step waits ({Step}, {Reason}).",
                step.GetType().Name,
                error is ApiErrorException ? error.Message : error.GetType().Name
            );
            return false;
        }
    }
}
