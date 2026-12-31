using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Receive;

// Writes an email of a mailbox to the tables: the message, what only an email has, and the names of its files. The files
// stay in the mailbox. The caller holds the lock of the user and saves.
internal sealed class EmailRows(ILookupDigest digest, TimeProvider clock)
{
    // The words of a mailbox that were not written here.
    public const string Mailbox = "mailbox";
    private const int MaxFiles = 100;
    private const int MaxType = 255;

    // How an email is in the mailbox now, by its labels.
    private const string Unread = "UNREAD";
    private const string Star = "STARRED";
    public const string Inbox = "INBOX";
    public const string Spam = "SPAM";
    public const string Trash = "TRASH";
    public const string Sent = "SENT";
    public const string Draft = "DRAFT";

    public static ReceiptEntry Receipt(
        MailboxEntry mailbox,
        string externalId,
        DateTimeOffset now,
        int index = 0
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            UserId = mailbox.UserId,
            Channel = Models.Messages.Constants.MessageChannels.Email,
            MailboxId = mailbox.Id,
            Provider = mailbox.Provider,
            Account = mailbox.Id.ToString("N"),
            ExternalId = externalId,
            Sender = "",
            State = ReceiptEntry.Waiting,
            NextAttemptUtc = now,
            CreatedUtc = now.AddMicroseconds(index),
        };

    public string? Header(string id) => id.Length == 0 ? null : MessageDigests.Header(digest, id);

    public string Address(string address) => MessageDigests.Address(digest, address);

    // Adds an email that is not here yet. Without the user's agreement to keep mail, only that it exists is saved, with its
    // IDs and no content.
    public MessageEntry Add(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        string externalId,
        string threadId,
        EmailContent content,
        bool kept,
        ConversationEntry thread,
        ParticipantEntry? participant,
        MessageEntry message
    )
    {
        var now = clock.GetUtcNow();
        message.ConversationId = thread.Id;
        message.ParticipantId = participant?.Id;
        message.Body = kept ? key.SealBody(message.Id, content.Text) : "";
        db.Messages.Add(message);
        Fill(db, key, New(db, message.Id, mailbox.Id), externalId, threadId, content, kept, now);
        return message;
    }

    public EmailEntry New(MessagesDbContext db, Guid message, Guid mailbox)
    {
        var row = new EmailEntry
        {
            Id = message,
            UserId = db.UserScope,
            MailboxId = mailbox,
            HeaderId = "",
            References = "",
            Subject = "",
            Sender = "",
            ReplyTo = "",
            To = "",
            Cc = "",
            Bcc = "",
            Nature = EmailEntry.Person,
            SavedUtc = clock.GetUtcNow(),
        };
        db.Emails.Add(row);
        return row;
    }

    // The names of files that wait here until the mailbox has the email.
    public async Task Files(
        MessagesDbContext db,
        UserKey key,
        EmailEntry row,
        IReadOnlyList<BusinessRules.EmailRules.Attachment> files,
        CancellationToken ct
    )
    {
        await db.Attachments.Where(file => file.MessageId == row.Id).ExecuteDeleteAsync(ct);
        for (var position = 0; position < files.Count; position++)
        {
            Add(
                db,
                key,
                row.Id,
                position,
                files[position].FileName,
                files[position].ContentType,
                files[position].Data.Length,
                null
            );
        }
    }

    private static void Add(
        MessagesDbContext db,
        UserKey key,
        Guid message,
        int position,
        string name,
        string type,
        long size,
        string? part
    )
    {
        var id = Guid.CreateVersion7();
        db.Attachments.Add(
            new()
            {
                Id = id,
                UserId = db.UserScope,
                MessageId = message,
                Position = position,
                Name = key.SealFile(id, Compose.EmailCompose.SafeName(name)),
                ContentType = type.Length <= MaxType ? type : "application/octet-stream",
                SizeBytes = size,
                PartId = part,
            }
        );
    }

    // Brings a row to what the mailbox has now: after DayByDay sent it, or after somebody changed a draft there.
    public async Task Refresh(
        MessagesDbContext db,
        UserKey key,
        EmailEntry row,
        string externalId,
        string threadId,
        EmailContent content,
        CancellationToken ct
    )
    {
        await db.Attachments.Where(file => file.MessageId == row.Id).ExecuteDeleteAsync(ct);
        Fill(db, key, row, externalId, threadId, content, kept: true, clock.GetUtcNow());
    }

    private void Fill(
        MessagesDbContext db,
        UserKey key,
        EmailEntry row,
        string externalId,
        string threadId,
        EmailContent content,
        bool kept,
        DateTimeOffset now
    )
    {
        row.ExternalId = externalId;
        row.ThreadId = threadId;
        row.HeaderDigest = Header(content.Headers.Id);
        row.Nature = content.Nature;
        row.Verified = content.Verified;
        row.Kept = kept;
        row.Shortened = kept && content.Shortened;
        Mark(row, content.Labels, now);
        if (!kept)
        {
            return;
        }
        key.Seal(row, content.Headers);
        row.SenderDigest = content.From == null ? null : Address(content.From);
        var position = 0;
        foreach (var file in content.Files.Take(MaxFiles))
        {
            Add(
                db,
                key,
                row.Id,
                position++,
                file.Filename!,
                EmailProjection.ContentType(file),
                file.Body!.Size,
                file.PartId
            );
        }
    }

    public static void Mark(EmailEntry row, IReadOnlySet<string> labels, DateTimeOffset now)
    {
        row.Seen = !labels.Contains(Unread);
        row.Starred = labels.Contains(Star);
        row.Inbox = labels.Contains(Inbox);
        row.Spam = labels.Contains(Spam);
        row.Trashed = labels.Contains(Trash);
        row.FlaggedUtc = now;
        row.MissingUtc = null;
    }

    // One change of labels in the mailbox. Nothing about reading here follows from it.
    public static void Mark(
        EmailEntry row,
        IReadOnlyCollection<string> labels,
        bool added,
        DateTimeOffset now
    )
    {
        row.Seen = labels.Contains(Unread) ? !added : row.Seen;
        row.Starred = labels.Contains(Star) ? added : row.Starred;
        row.Inbox = labels.Contains(Inbox) ? added : row.Inbox;
        row.Spam = labels.Contains(Spam) ? added : row.Spam;
        row.Trashed = labels.Contains(Trash) ? added : row.Trashed;
        row.FlaggedUtc = now;
    }
}
