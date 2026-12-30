using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Erasure;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;

// One email goes to the mailbox once and, after a lost answer, never again:
// 1. A worker claims the order, so two never decide about the same one.
// 2. The account, the record and the draft are read again. An order that waited is first looked for among the sent mail,
//    because a restored database does not know what was sent after its backup.
// 3. The attempt is saved, and only then the mailbox is asked.
// 4. The answer is saved. After a lost one a check looks for the email.
internal sealed class DispatchEmailCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailParcels parcels,
    EmailOutbox outbox,
    PlannerItems items,
    IUserDirectory users,
    ILogger<DispatchEmailCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<DispatchEmailCommand, bool>
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(5);

    public async Task<bool> Handle(DispatchEmailCommand command, CancellationToken ct)
    {
        var claim = Guid.NewGuid();
        await using var db = await store.Open(ct);
        var id = command.DispatchId;
        if (!await Claim(db, id, claim, ct))
        {
            return false;
        }
        var now = clock.GetUtcNow();
        var order = await db.Dispatches.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        var message = await db.Messages.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        var row = await db.Emails.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        EmailSession? session;
        try
        {
            session = await mailboxes.Open(row.MailboxId, ct);
            if (await Problem(db, order, message, session, now, ct) is var (state, reason))
            {
                await End(db, message, row, state, reason, ct);
                return true;
            }
            if (await db.Installations.AnyAsync(row => row.HeldUtc != null, ct))
            {
                await Wait(db, id, claim, "stopped", now + Later, ct);
                return true;
            }
            var late = order.Attempts > 0 || now - order.CreatedUtc > Fresh;
            if (late && await Find(db, id, row, session!, order.CreatedUtc, ct))
            {
                return true;
            }
            if (row.DraftId != null && await Changed(order, row, session!, ct))
            {
                await Return(db, message, ct);
                return true;
            }
        }
        catch (ApiErrorException error) when (Passes(error))
        {
            await Wait(db, id, claim, error.Message, now + Later, ct);
            return true;
        }
        catch (ApiErrorException error) when (row.DraftId != null && error.Message == "email_missing")
        {
            await End(db, message, row, MessageStates.Failed, "email_draft_gone", ct);
            return true;
        }
        if (await Begin(db, order, claim, ct) is not { } attempt)
        {
            return true;
        }
        EmailSent sent;
        try
        {
            // The mailbox may have the email from here on. A shutdown must not lose what it says.
            sent = await Send(session!, order, message, row);
        }
        catch (ApiErrorException error) when (error.Message != "email_send_unconfirmed")
        {
            await Refuse(db, order, message, row, attempt, error, CancellationToken.None);
            return true;
        }
        catch (Exception error)
        {
            // Nothing says how far the request came, so it counts as sent until a check finds out.
            logger.LogWarning("An email ended without an answer ({Reason}).", error.GetType().Name);
            var lost = clock.GetUtcNow();
            await MessageAttempts.Lose(
                db,
                attempt,
                id,
                lost + RetryRules.NextCheck(0, simulated: false),
                lost,
                CancellationToken.None
            );
            return true;
        }
        await outbox.Accepted(db, id, attempt, sent, CancellationToken.None);
        return true;
    }

    private async Task<bool> Claim(MessagesDbContext db, Guid id, Guid claim, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db
                .Dispatches.Where(row =>
                    row.Id == id
                    && row.MailboxId != null
                    && row.NotBeforeUtc <= now
                    && (
                        row.State == DispatchEntry.Queued
                        || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < now)
                    )
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, DispatchEntry.Claimed)
                            .SetProperty(row => row.ClaimId, claim)
                            .SetProperty(row => row.ClaimedUntilUtc, now + RetryRules.Claim),
                    ct
                ) == 1;
    }

    // Why it must not go out any more, or null.
    private async Task<(string State, string Reason)?> Problem(
        MessagesDbContext db,
        DispatchEntry order,
        MessageEntry message,
        EmailSession? session,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (order.ExpiresUtc <= now)
        {
            return (MessageStates.Expired, "too_late");
        }
        if (await users.Find(order.UserId, ct) == null)
        {
            return (MessageStates.Cancelled, "account_disabled");
        }
        if (session == null)
        {
            return (MessageStates.Failed, "email_disconnected");
        }
        if (session.Provider is not IEmailSender)
        {
            return (MessageStates.Failed, "message_unsupported");
        }
        if (
            order.Use == EmailOutbox.Replies
            && await db.Participants.AnyAsync(
                person =>
                    person.Id == message.ParticipantId
                    && (person.BlockedUtc != null || person.RemovedUtc != null),
                ct
            )
        )
        {
            return (MessageStates.Cancelled, "blocked");
        }
        if (order.Facts.Length > 0)
        {
            var thread = await db
                .Conversations.AsNoTracking()
                .SingleAsync(row => row.Id == message.ConversationId, ct);
            var item = await items.Find(thread.ItemKind, thread.ItemId, ct);
            if (item is not { Completed: false } || items.Facts(item) != order.Facts)
            {
                return (MessageStates.Cancelled, "item_changed");
            }
        }
        return null;
    }

    // The mailbox was not reached or is busy, so the order can wait. Nothing was sent yet.
    private static bool Passes(ApiErrorException error) =>
        error.Message
            is "email_busy"
                or "email_unavailable"
                or "storage_unavailable"
                or "provider_unavailable";

    private async Task<bool> Find(
        MessagesDbContext db,
        Guid id,
        EmailEntry row,
        EmailSession session,
        DateTimeOffset since,
        CancellationToken ct
    )
    {
        var found = await session.Use<IEmailSender>().FindSent(session.Token, id.ToString("N"), since, ct);
        if (found == null || session.Provider is not IEmailReader reader)
        {
            return false;
        }
        var item = await reader.Get(session.Token, found.Id, ct);
        var key = await store.Key(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var present = await db.Emails.SingleAsync(entry => entry.Id == id, ct);
        await outbox.Found(db, key, present, item, EmailReading.Read(reader, item), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await parcels.Forget(row.ContentKey);
        return true;
    }

    // The saved attempt, or null when somebody cancelled the order a moment ago.
    private async Task<Guid?> Begin(
        MessagesDbContext db,
        DispatchEntry order,
        Guid claim,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var mine = await db
            .Dispatches.Where(row =>
                row.Id == order.Id && row.State == DispatchEntry.Claimed && row.ClaimId == claim
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, DispatchEntry.Sending)
                        .SetProperty(row => row.Attempts, row => row.Attempts + 1),
                ct
            );
        if (mine == 0)
        {
            return null;
        }
        var id = Guid.NewGuid();
        db.Attempts.Add(
            new()
            {
                Id = id,
                UserId = order.UserId,
                DispatchId = order.Id,
                Reference = id.ToString("N"),
                Provider = order.Provider,
                Account = order.MailboxId!.Value.ToString("N"),
                Status = AttemptEntry.Created,
                Settled = true,
                NextCheckUtc = now + RetryRules.Claim,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return id;
    }

    private async Task<EmailSent> Send(
        EmailSession session,
        DispatchEntry order,
        MessageEntry message,
        EmailEntry row
    )
    {
        if (row.DraftId != null)
        {
            return await session
                .Use<IEmailDrafts>()
                .SendDraft(session.Token, row.DraftId, CancellationToken.None);
        }
        var key = await store.Key(CancellationToken.None);
        var bytes = EmailMime.Build(
            message.Id,
            key.Open(row),
            key.OpenBody(message.Id, message.Body),
            await parcels.Open(key, row, CancellationToken.None)
        );
        // Exactly what was approved goes out, or nothing.
        return EmailOutbox.Digest(bytes) == order.Destination
            ? await session
                .Use<IEmailSender>()
                .Send(session.Token, bytes, CancellationToken.None, row.ThreadId)
            : throw new ApiErrorException("email_file_missing", 409);
    }

    // The mailbox sends what the draft says by then, so one that is not what the user approved must not go.
    private static async Task<bool> Changed(
        DispatchEntry order,
        EmailEntry row,
        EmailSession session,
        CancellationToken ct
    )
    {
        var drafts = session.Use<IEmailDrafts>();
        var present = await drafts.GetDraft(session.Token, row.DraftId!, full: false, ct);
        return EmailOutbox.Digest(row.DraftId!, present.Message!.Id) != order.Destination;
    }

    // Nothing was sent. It is a draft again, and the user looks at what it says now.
    private async Task Return(MessagesDbContext db, MessageEntry message, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await MessageRows.Orders(db, [message.Id], ct);
        await db
            .Messages.Where(row => row.Id == message.Id)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, MessageStates.Draft)
                        .SetProperty(row => row.Reason, "draft_changed")
                        .SetProperty(row => row.NeedsReview, true)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await db
            .Conversations.Where(row => row.Id == message.ConversationId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, true), ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task Wait(
        MessagesDbContext db,
        Guid id,
        Guid? claim,
        string reason,
        DateTimeOffset again,
        CancellationToken ct
    )
    {
        await db
            .Dispatches.Where(row => row.Id == id && (claim == null || row.ClaimId == claim))
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, DispatchEntry.Queued)
                        .SetProperty(row => row.NotBeforeUtc, again)
                        .SetProperty(row => row.ClaimId, (Guid?)null),
                ct
            );
        await db
            .Messages.Where(row => row.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Reason, reason), ct);
    }

    // The mailbox certainly did not take it. A busy one is asked again a few times.
    private async Task Refuse(
        MessagesDbContext db,
        DispatchEntry order,
        MessageEntry message,
        EmailEntry row,
        Guid attempt,
        ApiErrorException error,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        await db
            .Attempts.Where(row => row.Id == attempt)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Status, AttemptEntry.Rejected)
                        .SetProperty(row => row.NextCheckUtc, (DateTimeOffset?)null)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        if (
            Passes(error)
            && RetryRules.AfterRefusal(order.Attempts + 1) is { } wait
            && now + wait < order.ExpiresUtc
        )
        {
            await Wait(db, order.Id, null, error.Message, now + wait, ct);
            return;
        }
        await End(db, message, row, MessageStates.Failed, error.Message, ct);
    }

    private async Task End(
        MessagesDbContext db,
        MessageEntry message,
        EmailEntry row,
        string state,
        string reason,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db
                .Dispatches.Where(order => order.Id == message.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(order => order.State, DispatchEntry.Done), ct);
            await db
                .Messages.Where(entry => entry.Id == message.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(entry => entry.State, state)
                            .SetProperty(entry => entry.Reason, reason)
                            .SetProperty(entry => entry.Version, entry => entry.Version + 1)
                            .SetProperty(entry => entry.UpdatedUtc, now),
                    ct
                );
            await db
                .Conversations.Where(thread =>
                    thread.Id == message.ConversationId && message.Leg == MessageEntry.Participant
                )
                .ExecuteUpdateAsync(set => set.SetProperty(thread => thread.NeedsReview, true), ct);
            await db
                .Emails.Where(entry => entry.Id == message.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(entry => entry.ContentKey, (string?)null)
                            .SetProperty(entry => entry.ContentDigest, (string?)null)
                            .SetProperty(entry => entry.ContentSecret, (string?)null),
                    ct
                );
            await transaction.CommitAsync(ct);
        }
        await parcels.Forget(row.ContentKey);
    }
}
