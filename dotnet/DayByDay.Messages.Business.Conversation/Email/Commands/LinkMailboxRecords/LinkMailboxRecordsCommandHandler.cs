using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.LinkMailboxRecords;

// A task or an event that an earlier email made still names that email as its source. Now that the email is here, its
// conversation shows the record. Only emails of the same mailbox count, and nothing in the planner changes.
internal sealed class LinkMailboxRecordsCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    PlannerItems items,
    MessageThreads threads,
    Outcomes outcomes,
    EmailHistory history,
    TimeProvider clock
) : IRequestHandler<LinkMailboxRecordsCommand, bool>
{
    private const int Batch = 200;

    public async Task<bool> Handle(LinkMailboxRecordsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var import = await db.Imports.AsNoTracking().SingleAsync(row => row.Id == command.ImportId, ct);
        var source = mailboxes.Find(import.MailboxId)?.Provider.Source
            ?? throw new ApiErrorException("email_disconnected");
        var key = await store.Key(ct);
        var skip = int.TryParse(import.Cursor, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var page = await db
            .Emails.AsNoTracking()
            .Where(row => row.MailboxId == import.MailboxId && row.Kept)
            .OrderBy(row => row.SavedUtc)
            .ThenBy(row => row.Id)
            .Skip(skip)
            .Take(Batch)
            .ToArrayAsync(ct);
        // The same name that sorting gives an email as the source of a record.
        var names = page.Select(row =>
                (row.Id, Name: key.Open(row).Id is { Length: > 0 } id ? id : row.ExternalId)
            )
            .Where(row => row.Name != null)
            .ToLookup(row => row.Name!, row => row.Id);
        var records = await items.Made(source, [.. names.Select(name => name.Key)], ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await MailboxImport.Same(db, import, ct) is not { } row)
        {
            return false;
        }
        foreach (var (name, item) in records)
        {
            foreach (var id in names[name].Take(1))
            {
                row.Linked += await Link(db, id, item, ct) ? 1 : 0;
            }
        }
        MailboxImport.Go(
            row,
            page.Length == Batch ? (skip + Batch).ToString(CultureInfo.InvariantCulture) : null,
            clock.GetUtcNow()
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (row.State == ImportEntry.Done)
        {
            await history.Record(
                "messages_import_done",
                EmailHistory.Target,
                [
                    new("Earlier mail", null, $"{row.Saved} messages copied"),
                    new("Tasks and events found", null, row.Linked.ToString(CultureInfo.InvariantCulture)),
                ]
            );
        }
        return true;
    }

    // False when the message showed already what came of it.
    private async Task<bool> Link(MessagesDbContext db, Guid id, PlannerItem item, CancellationToken ct)
    {
        var message = await db.Messages.SingleOrDefaultAsync(row => row.Id == id, ct);
        if (message?.ConversationId is not { } home)
        {
            return false;
        }
        var thread = await db.Conversations.SingleAsync(row => row.Id == home, ct);
        if (await db.Links.CountAsync(row => row.ConversationId == home, ct) < MessageLimits.MaxLinks)
        {
            await threads.Attach(db, thread, item, ct);
        }
        var plain = message.Effect == null;
        if (plain)
        {
            (message.Effect, message.ItemKind, message.ItemId) = (MessageEntry.Created, item.Kind, item.Id);
            await outcomes.Set(
                db,
                message,
                MessageStages.Sorting,
                MessageResults.Created,
                OutcomeEntry.Rule,
                EmailReasons.Earlier,
                item,
                ct
            );
        }
        await Ring(db, message, item, ct);
        await db.SaveChangesAsync(ct);
        return plain;
    }

    // A line of the bell from before the email was here leads to it from now on.
    private static async Task Ring(
        MessagesDbContext db,
        MessageEntry message,
        PlannerItem item,
        CancellationToken ct
    )
    {
        var line = await db
            .Notifications.OrderBy(row => row.CreatedUtc)
            .FirstOrDefaultAsync(
                row =>
                    row.MessageId == null
                    && row.Kind == NotificationEntry.Record
                    && row.ItemKind == item.Kind
                    && row.ItemId == item.Id,
                ct
            );
        if (
            line != null
            && !await db.Notifications.AnyAsync(
                row => row.MessageId == message.Id && row.Kind == NotificationEntry.Record,
                ct
            )
        )
        {
            line.MessageId = message.Id;
        }
    }
}
