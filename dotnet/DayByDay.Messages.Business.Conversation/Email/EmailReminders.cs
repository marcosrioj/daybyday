using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email;

// Reminders by email go from a mailbox of the user to itself, so nobody else can ever get one. The user asks for each one.
internal sealed class EmailReminders(
    MessageStore store,
    Mailboxes mailboxes,
    MessagePreferences preferences,
    PlannerItems items,
    EmailThreads threads,
    MessageThreads conversations,
    MessageOrders orders,
    EmailOutbox outbox,
    IUserDirectory users,
    TimeProvider clock
) : IReminderChannel
{
    private const string Subject = "Reminder: ";

    public string Id => MessageChannels.Email;

    public async Task<(ReminderWay? Way, string? Problem)> Find(
        MessagesDbContext db,
        Guid? mailbox,
        CancellationToken ct
    )
    {
        if (mailbox is not { } id || mailboxes.Find(id) is not { } connected)
        {
            return (null, "email_disconnected");
        }
        return connected.Can<IEmailSender>()
            ? (await Way(db, connected, ct), null)
            : (null, "message_unsupported");
    }

    public Task<string?> Missing(MessagesDbContext db, CancellationToken ct)
    {
        var all = mailboxes.All();
        return Task.FromResult(
            all.Length == 0 ? CapabilityRules.Disconnected
            : all.Any(mailbox => mailbox.Can<IEmailSender>()) ? null
            : CapabilityRules.Unsupported
        );
    }

    public async Task<ReminderWay> Require(MessagesDbContext db, Guid? mailbox, CancellationToken ct)
    {
        var connected = mailboxes.Choose(mailbox);
        connected.Need<IEmailSender>();
        return await Way(db, connected, ct);
    }

    private async Task<EmailReminderWay> Way(
        MessagesDbContext db,
        ConnectedMailbox connected,
        CancellationToken ct
    )
    {
        var row = await mailboxes.Row(db, connected, ct);
        return new(row, (await preferences.For(db, row, ct)).Local);
    }

    public async Task<string?> Problem(MessagesDbContext db, ReminderWay way, CancellationToken ct) =>
        await users.Find(store.UserId, ct) == null ? "account_disabled" : null;

    public async Task<MessageEntry> Write(
        MessagesDbContext db,
        ReminderWay way,
        PlannerItem item,
        ReminderRules.Plan plan,
        string order,
        CancellationToken ct
    )
    {
        var mailbox = ((EmailReminderWay)way).Mailbox;
        var key = await store.Key(ct);
        var subject = Subject + EmailCompose.Line(item.Title);
        subject = subject[..Math.Min(subject.Length, EmailRules.MaxSubject)];
        var thread = await db.Conversations.SingleOrDefaultAsync(
            row =>
                row.MailboxId == mailbox.Id
                && row.Kind == ConversationEntry.Personal
                && row.State == ConversationEntry.Open
                && row.ItemKind == item.Kind
                && row.ItemId == item.Id,
            ct
        );
        if (thread == null)
        {
            thread = threads.Begin(db, key, mailbox.Id, null, subject, null, own: true, clock.GetUtcNow());
            await conversations.Attach(db, thread, item, ct);
        }
        else
        {
            await orders.Cancel(
                db,
                new(Conversation: thread.Id, Kind: MessageEntry.Reminder),
                MessageStates.Cancelled,
                "replaced",
                ct
            );
        }
        var text = WordingRules.ReminderEmail(item, way.Usual.Zone, item.Simple);
        return await outbox.Send(
            db,
            key,
            mailbox,
            new(
                MessageEntry.Reminder,
                new(
                    "",
                    await Earlier(db, key, thread, ct),
                    subject,
                    mailbox.Address,
                    [],
                    [mailbox.Address],
                    [],
                    []
                ),
                text,
                text,
                [],
                null,
                thread.ThreadId
            ),
            new(order, EmailOutbox.Reminders, items.Facts(item), plan.ExpiresUtc!.Value),
            null,
            thread,
            null,
            ct
        );
    }

    // The IDs of the last reminder in the conversation, which keep the next one in the same thread of the mailbox.
    private static async Task<string> Earlier(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        CancellationToken ct
    )
    {
        var last = await db
            .Emails.AsNoTracking()
            .Where(row =>
                row.HeaderDigest != null
                && db.Messages.Any(message =>
                    message.Id == row.Id
                    && message.ConversationId == thread.Id
                    && message.Kind == MessageEntry.Reminder
                )
            )
            .OrderByDescending(row => row.SavedUtc)
            .FirstOrDefaultAsync(ct);
        return last == null ? "" : key.Open(last).Id;
    }
}
