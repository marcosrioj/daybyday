using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// A draft is saved here and, when the mailbox can hold drafts and the user allowed it, there too. Somebody can change it
// there with another program, so each look compares the two first. What the mailbox has counts, as another version.
internal sealed class EmailDrafts(
    MessageStore store,
    Mailboxes mailboxes,
    EmailRows rows,
    EmailThreads threads,
    EmailParcels parcels,
    ILogger<EmailDrafts> logger,
    TimeProvider clock
)
{
    // A draft as it is now. Gone says that the mailbox had it and does not any more: somebody sent or deleted it there. Locked
    // says that the mailbox holds it and the user no longer lets DayByDay change anything there.
    public sealed record Opened(
        Guid Id,
        Guid ThreadId,
        int Version,
        DateTimeOffset UpdatedUtc,
        EmailSession Session,
        EmailLetter Letter,
        string? RemoteId,
        bool Gone,
        bool Locked
    )
    {
        // Part of an approval, so that a changed draft needs another one.
        public string Name => $"{Id:N}:{Version}";

        public string? Problem =>
            Gone ? "draft_gone"
            : Locked ? "draft_locked"
            : null;

        // Only one that is where it was can be changed or sent.
        public Opened Usable() =>
            Gone ? throw new ApiErrorException("email_draft_gone", 409)
            : Locked ? throw new ApiErrorException("email_modify_denied")
            : this;
    }

    public static async Task<(MessageEntry Message, EmailEntry Email)> Find(
        MessagesDbContext db,
        Guid id,
        CancellationToken ct
    )
    {
        var message = await db.Messages.SingleOrDefaultAsync(
            row => row.Id == id && row.Channel == MessageChannels.Email && row.Direction == MessageEntry.Out,
            ct
        ) ?? throw new ApiErrorException("message_draft_missing", 404);
        return message.State == MessageStates.Draft
            ? (message, await db.Emails.SingleAsync(row => row.Id == id, ct))
            : throw new ApiErrorException("message_draft_sent", 409);
    }

    public async Task<Opened> Open(Guid id, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var (message, row) = await Find(db, id, ct);
        var session = await mailboxes.Require(row.MailboxId, ct);
        EmailItem? remote = null;
        var gone = false;
        if (row.DraftId != null && Held(session) is { } drafts)
        {
            try
            {
                remote = (await drafts.GetDraft(session.Token, row.DraftId, full: true, ct)).Message;
            }
            catch (ApiErrorException error) when (error.Message == "email_missing")
            {
                gone = true;
            }
            if (remote != null && remote.Id != row.ExternalId)
            {
                (message, row) = await Refresh(db, key, id, (IEmailReader)session.Provider, remote, ct);
            }
        }
        return new(
            id,
            message.ConversationId!.Value,
            message.Version,
            message.UpdatedUtc,
            session,
            Letter(key, message, row) with
            {
                Files = await parcels.Open(key, row, ct),
                Held = remote == null ? [] : [.. EmailProjection.AttachmentParts(remote.Payload)],
            },
            row.DraftId,
            gone,
            row.DraftId != null && Held(session) == null
        );
    }

    // What is saved here, without its files.
    public static EmailLetter Letter(UserKey key, MessageEntry message, EmailEntry row)
    {
        var text = key.OpenBody(message.Id, message.Body);
        return new(message.Kind, key.Open(row), text, text, [], null, row.ThreadId);
    }

    // The mailbox holds drafts and the user allowed DayByDay to change it.
    private static IEmailDrafts? Held(EmailSession session) =>
        session.CanManage && session.Provider is IEmailReader ? session.Provider as IEmailDrafts : null;

    private async Task<(MessageEntry, EmailEntry)> Refresh(
        MessagesDbContext db,
        UserKey key,
        Guid id,
        IEmailReader reader,
        EmailItem remote,
        CancellationToken ct
    )
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var (message, row) = await Find(db, id, ct);
        if (remote.Id != row.ExternalId)
        {
            var content = EmailReading.Read(reader, remote);
            await rows.Refresh(db, key, row, remote.Id, remote.ThreadId, content, ct);
            message.Body = key.SealBody(message.Id, content.Text);
            message.Version++;
            message.UpdatedUtc = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return (message, row);
    }

    // Gives a draft of the mailbox a conversation, an ID and a version here, like every other one. The mailbox keeps it. The
    // caller holds the lock of the user and saves.
    public async Task<Guid> Adopt(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        string name,
        EmailItem item,
        EmailContent content,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var people = await threads.People(db, key, content.Headers, content.Names, mailbox.Address, ct);
        var thread = await EmailThreads.Find(db, mailbox.Id, item.ThreadId, ct)
            ?? threads.Begin(
                db,
                key,
                mailbox.Id,
                item.ThreadId,
                content.Headers.Subject,
                people.FirstOrDefault(),
                own: false,
                now
            );
        var message = new MessageEntry
        {
            Id = Guid.NewGuid(),
            UserId = db.UserScope,
            Channel = MessageChannels.Email,
            Direction = MessageEntry.Out,
            Leg = MessageEntry.Participant,
            Kind = MessageEntry.Text,
            Body = "",
            State = MessageStates.Draft,
            Currency = "",
            Source = EmailRows.Mailbox,
            Version = 1,
            CreatedUtc = content.Utc ?? now,
            UpdatedUtc = now,
        };
        rows.Add(
            db,
            key,
            mailbox,
            item.Id,
            item.ThreadId,
            content,
            true,
            thread,
            people.FirstOrDefault(),
            message
        );
        db.Emails.Local.Single(row => row.Id == message.Id).DraftId = name;
        await threads.Join(db, thread, people, told: null, ct);
        return message.Id;
    }

    // The files that the mailbox holds, for a change that keeps them.
    public static async Task<EmailRules.Attachment[]> Files(
        Opened draft,
        EmailFiles.Limits limits,
        CancellationToken ct
    )
    {
        var files = new List<EmailRules.Attachment>(draft.Letter.Files);
        if (draft.Letter.Held.Length == 0)
        {
            return [.. files];
        }
        var drafts = Held(draft.Session)!;
        var remote = (await drafts.GetDraft(draft.Session.Token, draft.RemoteId!, full: true, ct)).Message!;
        files.AddRange(
            await EmailCompose.Files(
                (IEmailReader)draft.Session.Provider,
                draft.Session.Token,
                remote,
                limits,
                limits.Bytes,
                ct
            )
        );
        return [.. files];
    }

    // Changes a draft that the mailbox holds, before anything is saved here. The mailbox sends what it has, so this copy must
    // never be ahead of it. Null when only DayByDay has the draft.
    public static async Task<EmailDraftItem?> Change(
        Opened draft,
        EmailLetter letter,
        CancellationToken ct
    ) =>
        draft.RemoteId == null
            ? null
            : await Held(draft.Session)!
                .UpdateDraft(
                    draft.Session.Token,
                    draft.RemoteId,
                    EmailMime.Build(draft.Id, letter.Headers, letter.Text, letter.Files),
                    letter.ThreadId,
                    ct
                );

    // What the mailbox calls a draft that it has now.
    public static void Take(EmailEntry row, EmailDraftItem saved)
    {
        row.DraftId = saved.Id;
        row.ExternalId = saved.Message!.Id;
        row.ThreadId = saved.Message.ThreadId;
        (row.ContentKey, row.ContentDigest, row.ContentSecret) = (null, null, null);
    }

    // Puts a draft that is saved here in the mailbox too. When the mailbox does not take it, the draft still waits here with
    // its files.
    public async Task Mirror(Guid id, EmailSession session, EmailLetter letter, CancellationToken ct)
    {
        if (Held(session) is not { } drafts)
        {
            return;
        }
        await using var db = await store.Open(ct);
        EmailDraftItem saved;
        try
        {
            var bytes = EmailMime.Build(id, letter.Headers, letter.Text, letter.Files);
            saved = await drafts.CreateDraft(session.Token, bytes, letter.ThreadId, ct);
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("The mailbox did not take a draft ({Reason}).", error.Message);
            return;
        }
        string? stored;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            var row = await db.Emails.SingleAsync(row => row.Id == id, ct);
            stored = row.ContentKey;
            Take(row, saved);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await parcels.Forget(stored);
    }
}
