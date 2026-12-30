using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.ApplyReceipt;
using DayByDay.Messages.Business.Conversation.Commands.PlanReminder;
using DayByDay.Messages.Business.Conversation.Commands.PurgeMessages;
using DayByDay.Messages.Business.Conversation.Commands.SortMessage;
using DayByDay.Messages.Business.Conversation.Email.Commands.CheckEmailAttempt;
using DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;
using DayByDay.Messages.Business.Conversation.Email.Commands.RunMailboxImport;
using DayByDay.Messages.Business.Conversation.Email.Commands.SyncMailbox;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsAttempt;
using DayByDay.Messages.Business.Conversation.Sms.Commands.DispatchSms;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Business.Session.Users;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Commands.RunMessages;

// The answers by text come first, because one of them can stop what waits to be sent, and then the mailboxes with what came
// to them. A step that fails is tried again later and holds nothing else back. The steps act as the user, through the channel
// that they are about, and each channel works without the other one.
internal sealed class RunMessagesCommandHandler(
    MessageStore store,
    SmsPolicy policy,
    IServiceScopeFactory scopes,
    ILogger<RunMessagesCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<RunMessagesCommand, bool>
{
    // What one run does of each kind. The next run goes on.
    private const int Batch = 50;

    // OpenAI can take its time over a message. After this long the reminders and messages that are due have their turn again.
    private static readonly TimeSpan Reading = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(5);

    // The scope in which the steps of one run act.
    private sealed record Run(MessagesDbContext Db, ActingUser Acting, ISender Sender)
    {
        public bool Worked { get; set; }
    }

    public async Task<bool> Handle(RunMessagesCommand command, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var acting = scope.ServiceProvider.GetRequiredService<ActingUser>();
        acting.Id = store.UserId;
        await using var db = await store.Open(ct);
        var run = new Run(db, acting, scope.ServiceProvider.GetRequiredService<ISender>());
        await Receipts(run, MessageChannels.Sms, ct);
        await Mailboxes(run, ct);
        await Receipts(run, MessageChannels.Email, ct);
        await Unfinished(run, ct);
        await Reminders(run, ct);
        await Orders(run, ct);
        await Attempts(run, ct);
        await Imports(run, ct);
        await Try(run, MessageChannels.Sms, new PurgeMessagesCommand(), ct);
        return run.Worked;
    }

    private async Task Receipts(Run run, string channel, CancellationToken ct)
    {
        var started = clock.GetUtcNow();
        var receipts = await run
            .Db.Receipts.Where(row =>
                row.Channel == channel && row.State == ReceiptEntry.Waiting && row.NextAttemptUtc <= started
            )
            .OrderBy(row => row.CreatedUtc)
            .Select(row => new
            {
                row.Id,
                row.Attempts,
                row.MailboxId,
            })
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var receipt in receipts)
        {
            if (clock.GetUtcNow() - started > Reading)
            {
                break;
            }
            if (await Try(run, channel, new ApplyReceiptCommand(receipt.Id), ct) != null)
            {
                var next = clock.GetUtcNow() + RetryRules.AfterFailure(receipt.Attempts);
                await run
                    .Db.Receipts.Where(row => row.Id == receipt.Id && row.State == ReceiptEntry.Waiting)
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(row => row.Attempts, row => row.Attempts + 1)
                                .SetProperty(row => row.NextAttemptUtc, next),
                        ct
                    );
            }
            if (receipt.MailboxId is { } mailbox)
            {
                await Count(run.Db, receipt.Id, mailbox, ct);
            }
            run.Worked = true;
        }
    }

    // What the last look at a mailbox came to. A message counts once it is finished.
    private static async Task Count(MessagesDbContext db, Guid receipt, Guid mailbox, CancellationToken ct)
    {
        if (await db.Receipts.AnyAsync(row => row.Id == receipt && row.State == ReceiptEntry.Waiting, ct))
        {
            return;
        }
        var result = await db
            .Outcomes.Where(row =>
                row.Stage == MessageStages.Sorting
                && db.Messages.Any(message => message.Id == row.MessageId && message.ReceiptId == receipt)
            )
            .Select(row => row.Status)
            .SingleOrDefaultAsync(ct);
        var created = result
            is MessageResults.Created
                or MessageResults.Linked
                or MessageResults.Offered
                or MessageResults.Suggested
            ? 1
            : 0;
        var ignored = result == MessageResults.Ignored ? 1 : 0;
        var failed = result == MessageResults.Failed ? 1 : 0;
        var skipped = 1 - created - ignored - failed;
        await db
            .Mailboxes.Where(row => row.Id == mailbox)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Created, row => row.Created + created)
                        .SetProperty(row => row.Ignored, row => row.Ignored + ignored)
                        .SetProperty(row => row.Failed, row => row.Failed + failed)
                        .SetProperty(row => row.Skipped, row => row.Skipped + skipped),
                ct
            );
    }

    // Each look plans the next one itself, also when it fails.
    private async Task Mailboxes(Run run, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ids = await run
            .Db.Mailboxes.Where(row => row.CheckUtc <= now)
            .OrderBy(row => row.CheckUtc)
            .Select(row => row.Id)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await Try(run, MessageChannels.Email, new SyncMailboxCommand(id), ct);
            run.Worked = true;
        }
    }

    // A message that was saved when the process stopped still has to be sorted. When this fails too, it stays unsorted and
    // says so, because asking OpenAI over and over again would cost something each time.
    private async Task Unfinished(Run run, CancellationToken ct)
    {
        var before = clock.GetUtcNow() - Later;
        var steps = await run
            .Db.Outcomes.Where(row =>
                row.Stage == MessageStages.Sorting && row.FinishedUtc == null && row.StartedUtc < before
            )
            .Join(
                run.Db.Messages.Where(row => row.ReceiptId != null),
                row => row.MessageId,
                message => message.Id,
                (row, message) =>
                    new
                    {
                        message.Id,
                        ReceiptId = message.ReceiptId!.Value,
                        message.Channel,
                    }
            )
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var step in steps)
        {
            var problem = await Try(run, step.Channel, new SortMessageCommand(step.ReceiptId), ct);
            var now = clock.GetUtcNow();
            await run
                .Db.Outcomes.Where(row =>
                    row.MessageId == step.Id && row.Stage == MessageStages.Sorting && row.FinishedUtc == null
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Status, MessageResults.Failed)
                            .SetProperty(row => row.Reason, problem ?? "interrupted")
                            .SetProperty(row => row.FinishedUtc, now),
                    ct
                );
            run.Worked = true;
        }
    }

    // While text messages are off, their reminders wait.
    private async Task Reminders(Run run, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var sms = policy.Provider != null;
        var reminders = await run
            .Db.Reminders.Where(row =>
                row.State == ReminderEntry.Active
                && row.CheckUtc <= now
                && (sms || row.Channel != MessageChannels.Sms)
            )
            .OrderBy(row => row.CheckUtc)
            .Select(row => new { row.Id, row.Channel })
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var reminder in reminders)
        {
            if (await Try(run, reminder.Channel, new PlanReminderCommand(reminder.Id), ct) != null)
            {
                var next = clock.GetUtcNow() + Later;
                await run
                    .Db.Reminders.Where(row => row.Id == reminder.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, next), ct);
            }
            run.Worked = true;
        }
    }

    private async Task Orders(Run run, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var orders = await run
            .Db.Dispatches.Where(row =>
                row.NotBeforeUtc <= now
                && (
                    row.State == DispatchEntry.Queued
                    || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < now)
                )
            )
            .OrderBy(row => row.NotBeforeUtc)
            .Select(row => new { row.Id, Email = row.MailboxId != null })
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var order in orders)
        {
            // One that fails keeps its claim, which ends by itself.
            await (
                order.Email
                    ? Try(run, MessageChannels.Email, new DispatchEmailCommand(order.Id), ct)
                    : Try(run, MessageChannels.Sms, new DispatchSmsCommand(order.Id), ct)
            );
            run.Worked = true;
        }
    }

    private async Task Attempts(Run run, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var attempts = await run
            .Db.Attempts.Where(row => row.NextCheckUtc <= now)
            .OrderBy(row => row.NextCheckUtc)
            .Join(
                run.Db.Dispatches,
                row => row.DispatchId,
                order => order.Id,
                (row, order) => new { row.Id, Email = order.MailboxId != null }
            )
            .Take(Batch)
            .ToArrayAsync(ct);
        foreach (var attempt in attempts)
        {
            // The next look is planned before each one, so a failure needs nothing more.
            await (
                attempt.Email
                    ? Try(run, MessageChannels.Email, new CheckEmailAttemptCommand(attempt.Id), ct)
                    : Try(run, MessageChannels.Sms, new CheckSmsAttemptCommand(attempt.Id), ct)
            );
            run.Worked = true;
        }
    }

    // One page of each. Everything else had its turn before.
    private async Task Imports(Run run, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ids = await run
            .Db.Imports.Where(row => row.FinishedUtc == null && row.NextUtc <= now)
            .OrderBy(row => row.NextUtc)
            .Select(row => row.Id)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await Try(run, MessageChannels.Email, new RunMailboxImportCommand(id), ct);
            run.Worked = true;
        }
    }

    // Null when it worked, else the reason. The log names the step and the kind of failure. It never holds a text, an address
    // or a phone.
    private async Task<string?> Try(Run run, string channel, IRequest<bool> step, CancellationToken ct)
    {
        run.Acting.Source = MessageHistory.SourceOf(channel);
        try
        {
            await run.Sender.Send(step, ct);
            return null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            var known = error is ApiErrorException ? error.Message : null;
            logger.LogWarning(
                "A message step waits ({Step}, {Reason}).",
                step.GetType().Name,
                known ?? error.GetType().Name
            );
            return known ?? "interrupted";
        }
    }
}
