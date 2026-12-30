using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Saves an email with the order to send it, or as a draft, and writes down what became of it. The caller holds the lock of the
// user and saves both in one transaction, so nothing is sent that is not saved.
internal sealed class EmailOutbox(
    MessageStore store,
    Mailboxes mailboxes,
    EmailThreads threads,
    MessageThreads conversations,
    EmailRows rows,
    EmailParcels parcels,
    EmailApprovals approvals,
    ICurrentUser user,
    TimeProvider clock
)
{
    // The kinds of order that go to a mailbox.
    public const string Use = "email";
    public const string Replies = "replies";
    public const string Reminders = "reminders";

    // What still waits after this long is not sent any more.
    public static readonly TimeSpan Life = TimeSpan.FromHours(24);

    private const string Prefix = "approval:";

    // Key names what is sent once. Facts is what a reminder says about its record, and empty for the words of a person.
    public sealed record Order(string Key, string Use, string Facts, DateTimeOffset ExpiresUtc);

    // One approval sends one email. Without an approval every request is an email of its own.
    public static string Key(string? approval, Guid message) =>
        approval == null ? $"direct:{message:N}" : Prefix + approval;

    // The message that this key already ordered, or null.
    public static Task<Guid?> Sent(MessagesDbContext db, string key, CancellationToken ct) =>
        db.Dispatches.Where(row => row.Key == key).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);

    // Saves an email and its order. Draft is the saved draft that becomes this email. Item is the record that the
    // conversation is about from now on, unless it is about another one already.
    public async Task<MessageEntry> Send(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        EmailLetter letter,
        Order order,
        PlannerItem? item,
        ConversationEntry? thread,
        MessageEntry? draft,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var message = await Write(db, key, mailbox, letter, item, thread, draft, MessageStates.Pending, ct);
        var row = db.Emails.Local.Single(row => row.Id == message.Id);
        db.Dispatches.Add(
            new()
            {
                Id = message.Id,
                UserId = db.UserScope,
                Key = order.Key,
                Purpose = "",
                Use = order.Use,
                Provider = mailbox.Provider,
                MailboxId = mailbox.Id,
                Recipient = "",
                Destination = Digest(message.Id, letter, row),
                Facts = order.Facts,
                State = DispatchEntry.Queued,
                NotBeforeUtc = now,
                ExpiresUtc = order.ExpiresUtc,
                CreatedUtc = now,
            }
        );
        return message;
    }

    // Keeps an email without sending it. Reason says why it waits for the user, or is null for a plain draft.
    public async Task<MessageEntry> Draft(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        EmailLetter letter,
        PlannerItem? item,
        ConversationEntry? thread,
        MessageEntry? draft,
        string? reason,
        CancellationToken ct
    )
    {
        var message = await Write(db, key, mailbox, letter, item, thread, draft, MessageStates.Draft, ct);
        message.Reason = reason;
        message.NeedsReview = reason != null;
        var home = await db.Conversations.SingleAsync(row => row.Id == message.ConversationId, ct);
        home.NeedsReview |= reason != null;
        return message;
    }

    private async Task<MessageEntry> Write(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        EmailLetter letter,
        PlannerItem? item,
        ConversationEntry? thread,
        MessageEntry? draft,
        string state,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var people = await threads.People(db, key, letter.Headers, null, mailbox.Address, ct);
        thread ??=
            draft != null ? await db.Conversations.SingleAsync(row => row.Id == draft.ConversationId, ct)
            : letter.ThreadId == null ? null
            : await EmailThreads.Find(db, mailbox.Id, letter.ThreadId, ct);
        thread ??= threads.Begin(
            db,
            key,
            mailbox.Id,
            letter.ThreadId,
            letter.Headers.Subject,
            people.FirstOrDefault(),
            own: letter.Kind == MessageEntry.Reminder,
            now
        );
        var message = draft;
        if (message == null)
        {
            message = new()
            {
                Id = Guid.NewGuid(),
                UserId = db.UserScope,
                Channel = MessageChannels.Email,
                ConversationId = thread.Id,
                ParentId = letter.Parent?.Id,
                Direction = MessageEntry.Out,
                Leg = MessageEntry.Participant,
                Kind = letter.Kind,
                Body = "",
                State = state,
                Currency = "",
                Source = store.Source,
                Agent = user.Agent,
                Version = 0,
                CreatedUtc = now,
            };
            db.Messages.Add(message);
        }
        // A draft can get other recipients.
        message.Leg = IntakeRules.IsToSelf(letter.Headers, mailbox.Address)
            ? MessageEntry.Owner
            : MessageEntry.Participant;
        message.ParticipantId = people.FirstOrDefault()?.Id;
        message.Body = key.SealBody(message.Id, letter.Text);
        message.State = state;
        message.Reason = null;
        message.NeedsReview = false;
        message.Version++;
        message.UpdatedUtc = now;
        var row = await db.Emails.SingleOrDefaultAsync(row => row.Id == message.Id, ct);
        if (row == null)
        {
            row = rows.New(db, message.Id, mailbox.Id);
            row.ThreadId = letter.ThreadId;
        }
        key.Seal(row, letter.Headers);
        row.Kept = true;
        row.Seen = true;
        var stored = row.ContentKey;
        // A draft that the mailbox has keeps its files there.
        if (row.DraftId == null)
        {
            await parcels.Put(key, row, letter.Files, ct);
        }
        if (letter.Held.Length == 0)
        {
            await rows.Files(db, key, row, letter.Files, ct);
        }
        await db.SaveChangesAsync(ct);
        await threads.Join(db, thread, people, told: state == MessageStates.Pending ? now : null, ct);
        threads.Touch(thread, now);
        if (item != null)
        {
            await conversations.Attach(db, thread, item, ct);
        }
        if (state == MessageStates.Pending)
        {
            // The question that waited for an answer has one now.
            thread.NeedsReview = false;
            await db.SaveChangesAsync(ct);
            await threads.Written(db, key, thread, now, ct);
        }
        if (stored != null && stored != row.ContentKey)
        {
            await parcels.Forget(stored);
        }
        return message;
    }

    // What names exactly the email that was approved: its bytes, or the version of the draft that the mailbox holds.
    private static string Digest(Guid id, EmailLetter letter, EmailEntry row) =>
        row.DraftId == null
            ? Digest(EmailMime.Build(id, letter.Headers, letter.Text, letter.Files))
            : Digest(row.DraftId, row.ExternalId!);

    // Every change of a draft gives it another message in the mailbox.
    public static string Digest(string draft, string message) =>
        Digest(System.Text.Encoding.UTF8.GetBytes($"{draft}:{message}"));

    public static string Digest(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

    // The user's own words as an answer to the last email of a person. The reason comes back when they can only wait as a
    // draft.
    public async Task<string?> Relay(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        ConversationEntry thread,
        ParticipantEntry participant,
        string words,
        string order,
        CancellationToken ct
    )
    {
        var last = await db
            .Messages.Where(row =>
                row.ConversationId == thread.Id
                && row.ParticipantId == participant.Id
                && row.Direction == MessageEntry.In
            )
            .Join(
                db.Emails.Where(row => row.Kept),
                row => row.Id,
                email => email.Id,
                (row, email) => new { row, email }
            )
            .OrderByDescending(pair => pair.row.CreatedUtc)
            .FirstOrDefaultAsync(ct);
        var parent =
            last == null
                ? null
                : new EmailParent(
                    last.row.Id,
                    last.email.ExternalId,
                    thread.ThreadId,
                    EmailReading.Read(key, last.row, last.email),
                    null
                );
        var letter = EmailLetters.Answer(
            mailbox.Address,
            key.OpenAddress(participant.Id, participant.Address),
            parent,
            key.OpenTitle(thread.Id, thread.Title),
            words
        );
        var connected = mailboxes.Find(mailbox.Id);
        var problem =
            participant.BlockedUtc != null ? "blocked"
            : connected == null ? "disconnected"
            : !connected.Can<IEmailSender>() ? "unsupported"
            : null;
        if (problem != null)
        {
            await Draft(db, key, mailbox, letter, null, thread, null, problem, ct);
            return problem;
        }
        await Send(
            db,
            key,
            mailbox,
            letter,
            new(order, Replies, "", clock.GetUtcNow() + Life),
            null,
            thread,
            null,
            ct
        );
        return null;
    }

    // The provider took the email. It says what it calls it, and the mailbox shows the rest a moment later.
    public async Task Accepted(
        MessagesDbContext db,
        Guid id,
        Guid attempt,
        EmailSent sent,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        db.ChangeTracker.Clear();
        var message = await db.Messages.SingleAsync(row => row.Id == id, ct);
        var row = await db.Emails.SingleAsync(row => row.Id == id, ct);
        var stored = row.ContentKey;
        if (message.State != MessageStates.Sent)
        {
            message.State = MessageStates.Accepted;
            message.Reason = null;
            message.NeedsReview = false;
            message.AcceptedUtc = now;
            message.UpdatedUtc = now;
            message.Version++;
        }
        Take(row, sent.Id, sent.ThreadId);
        await Tie(db, message, sent.ThreadId, ct);
        var request = await db.Attempts.SingleAsync(row => row.Id == attempt, ct);
        request.ExternalId = sent.Id;
        request.Status = MessageStates.Accepted;
        request.UpdatedUtc = now;
        request.NextCheckUtc = message.State == MessageStates.Sent ? null : now;
        await db
            .Dispatches.Where(order => order.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(order => order.State, DispatchEntry.Done), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await parcels.Forget(stored);
    }

    // The mailbox shows the email among the sent ones, whoever pressed the button. The caller holds the lock and saves.
    public async Task Found(
        MessagesDbContext db,
        UserKey key,
        EmailEntry row,
        EmailItem item,
        EmailContent content,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var message = await db.Messages.SingleAsync(entry => entry.Id == row.Id, ct);
        var before = message.State;
        await rows.Refresh(db, key, row, item.Id, item.ThreadId, content, ct);
        Take(row, item.Id, item.ThreadId);
        await Tie(db, message, item.ThreadId, ct);
        if (before is MessageStates.Draft)
        {
            // Somebody finished the draft with another program.
            message.Body = key.SealBody(message.Id, content.Text);
        }
        if (before is not (MessageStates.Sent or MessageStates.Failed) || message.Reason != EmailEntry.Bounce)
        {
            message.State = MessageStates.Sent;
            message.Reason = null;
            message.NeedsReview = false;
        }
        message.AcceptedUtc ??= content.Utc ?? now;
        message.UpdatedUtc = now;
        message.Version++;
        await db
            .Attempts.Where(attempt =>
                attempt.DispatchId == row.Id && attempt.Status != AttemptEntry.Rejected
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(attempt => attempt.Status, MessageStates.Sent)
                        .SetProperty(attempt => attempt.ExternalId, item.Id)
                        .SetProperty(attempt => attempt.NextCheckUtc, (DateTimeOffset?)null)
                        .SetProperty(attempt => attempt.UpdatedUtc, now),
                ct
            );
        await db
            .Dispatches.Where(order => order.Id == row.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(order => order.State, DispatchEntry.Done), ct);
    }

    // The files are in the mailbox now.
    private static void Take(EmailEntry row, string id, string thread)
    {
        row.ExternalId = id;
        row.ThreadId = thread;
        row.DraftId = null;
        (row.ContentKey, row.ContentDigest, row.ContentSecret) = (null, null, null);
    }

    // A new email gets its thread from the mailbox. When that thread is a conversation already, the email belongs there.
    private static async Task Tie(
        MessagesDbContext db,
        MessageEntry message,
        string threadId,
        CancellationToken ct
    )
    {
        var thread = await db.Conversations.SingleAsync(row => row.Id == message.ConversationId, ct);
        if (thread.ThreadId == threadId)
        {
            return;
        }
        var other = await EmailThreads.Find(db, thread.MailboxId!.Value, threadId, ct);
        if (other == null)
        {
            if (thread.ThreadId == null)
            {
                thread.ThreadId = threadId;
            }
            return;
        }
        message.ConversationId = other.Id;
        other.LastUtc = message.CreatedUtc > other.LastUtc ? message.CreatedUtc : other.LastUtc;
        if (!await db.Messages.AnyAsync(row => row.ConversationId == thread.Id && row.Id != message.Id, ct))
        {
            db.Conversations.Remove(thread);
        }
    }

    // Draft names a saved draft with its version, or is empty.
    public MessagePreviewResultDto Preview(
        EmailSession session,
        EmailLetter letter,
        string draft,
        string? problem = null
    ) =>
        new(
            MessageChannels.Email,
            null,
            new(
                MessageAccounts.Email(session.Id, session.Provider.Id, session.Email),
                session.Email,
                letter.Headers.To,
                letter.Headers.Cc,
                letter.Headers.Bcc,
                letter.Headers.Subject,
                letter.Own,
                letter.Quotes,
                [
                    .. letter.Held.Select(part => new EmailPreviewFileDto(
                        EmailCompose.SafeName(part.Filename!),
                        EmailProjection.ContentType(part),
                        part.Body!.Size
                    )),
                    .. letter.Files.Select(file => new EmailPreviewFileDto(
                        file.FileName,
                        file.ContentType,
                        file.Data.Length
                    )),
                ],
                approvals.New(letter, session.Id, draft),
                problem
                    ?? (
                        letter.Headers.To.Length == 0 ? "no_recipient"
                        : session.Provider is not IEmailSender ? "unsupported"
                        : null
                    )
            )
        );

    // What became of an email that was just ordered.
    public async Task<MessageSendResultDto> Result(Guid id, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var message = await db.Messages.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        return new(message.Id, message.ConversationId, message.State, message.Reason, null);
    }

    // One that did not go out, or of which nobody knows, is an error that names its message.
    public static MessageSendResultDto Confirmed(MessageSendResultDto sent)
    {
        var code = sent.State switch
        {
            MessageStates.Unknown => "email_send_unconfirmed",
            // Somebody changed the draft in the mailbox after it was approved.
            MessageStates.Draft => "revision_conflict",
            MessageStates.Failed or MessageStates.Cancelled or MessageStates.Expired => sent.Reason
                ?? "email_unavailable",
            _ => null,
        };
        return code == null
            ? sent
            : throw new ApiErrorException(code, Status(code))
            {
                Details = new Dictionary<string, object?>
                {
                    ["messageId"] = sent.MessageId,
                    ["threadId"] = sent.ThreadId,
                    ["state"] = sent.State,
                },
            };
    }

    private static int Status(string code) =>
        code switch
        {
            "email_send_unconfirmed" => 502,
            "email_busy" or "email_unavailable" or "provider_reconnect" => 503,
            "email_missing" => 404,
            "revision_conflict" or "email_file_missing" or "email_draft_gone" => 409,
            _ => 422,
        };
}
