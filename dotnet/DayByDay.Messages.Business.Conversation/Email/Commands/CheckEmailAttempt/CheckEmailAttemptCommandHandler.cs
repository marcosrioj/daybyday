using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CheckEmailAttempt;

// The mailbox shows what was sent. An email whose answer was lost is found there by the ID in its header. When it is not
// there, its outcome stays unknown and the user looks at it. It is never sent again.
internal sealed class CheckEmailAttemptCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailOutbox outbox,
    TimeProvider clock
) : IRequestHandler<CheckEmailAttemptCommand, bool>
{
    // The clock of the mailbox can differ a little.
    private static readonly TimeSpan Slack = TimeSpan.FromMinutes(5);

    public async Task<bool> Handle(CheckEmailAttemptCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        var attempt = await db
            .Attempts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == command.AttemptId && row.NextCheckUtc <= now, ct);
        if (attempt == null)
        {
            return false;
        }
        // Only one worker looks, and the next look is planned before the mailbox is asked.
        var next = now + RetryRules.NextCheck(attempt.Checks + 1, simulated: false);
        var mine =
            await db
                .Attempts.Where(row => row.Id == attempt.Id && row.Checks == attempt.Checks)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Checks, row => row.Checks + 1)
                            .SetProperty(row => row.NextCheckUtc, next),
                    ct
                ) == 1;
        if (!mine)
        {
            return false;
        }
        if (attempt.Status == AttemptEntry.Created)
        {
            // The process ended between saving the attempt and saving its answer.
            await MessageAttempts.Lose(db, attempt.Id, attempt.DispatchId, next, now, ct);
        }
        var session = await mailboxes.Open(Guid.ParseExact(attempt.Account, "N"), ct);
        if (session is not { Provider: IEmailSender sender and IEmailReader reader })
        {
            return false;
        }
        var name = attempt.ExternalId
            ?? (
                await sender.FindSent(
                    session.Token,
                    attempt.DispatchId.ToString("N"),
                    attempt.CreatedUtc - Slack,
                    ct
                )
            )?.Id;
        EmailItem? item = null;
        try
        {
            item = name == null ? null : await reader.Get(session.Token, name, ct);
        }
        catch (ApiErrorException error) when (error.Message == "email_missing")
        {
            // The user deleted it already. Nothing is left to learn about it.
            next = null;
        }
        if (item == null)
        {
            if (next == null)
            {
                await Leave(db, attempt, ct);
            }
            return false;
        }
        var key = await store.Key(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Emails.SingleAsync(row => row.Id == attempt.DispatchId, ct);
        await outbox.Found(db, key, row, item, EmailReading.Read(reader, item), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    // Nobody can tell any more whether the email was sent, so the user decides what to do.
    private static async Task Leave(MessagesDbContext db, AttemptEntry attempt, CancellationToken ct)
    {
        await db
            .Attempts.Where(row => row.Id == attempt.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NextCheckUtc, (DateTimeOffset?)null), ct);
        await db
            .Messages.Where(row => row.Id == attempt.DispatchId && row.State == MessageStates.Unknown)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, true), ct);
        await db
            .Conversations.Where(thread =>
                db.Messages.Any(row =>
                    row.Id == attempt.DispatchId && row.ConversationId == thread.Id && row.NeedsReview
                )
            )
            .ExecuteUpdateAsync(set => set.SetProperty(thread => thread.NeedsReview, true), ct);
    }
}
