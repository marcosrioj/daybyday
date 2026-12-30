using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxMessages;

// The same messages are kept as when they arrive, with the difference that nothing follows from them: no unread count, no
// review, no notification and no question to OpenAI. A message that arrived a moment ago is left to the look at new mail.
internal sealed class CopyMailboxMessagesCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailRows rows,
    EmailThreads threads,
    Outcomes outcomes,
    TimeProvider clock
) : IRequestHandler<CopyMailboxMessagesCommand, bool>
{
    public async Task<bool> Handle(CopyMailboxMessagesCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var import = await db.Imports.AsNoTracking().SingleAsync(row => row.Id == command.ImportId, ct);
        var session = await mailboxes.Open(import.MailboxId, ct)
            ?? throw new ApiErrorException("email_disconnected");
        var reader = session.Use<IEmailReader>();
        var page = await reader.List(
            session.Token,
            reader.Query(new(Since: import.SinceUtc, Before: import.UntilUtc)),
            [],
            spamTrash: false,
            import.Cursor,
            MailboxImport.Page,
            ct
        );
        // A draft is among the messages of the mailbox too. The part for drafts counts and copies it.
        var drafts = await Drafts(db, import, page.Ids, ct);
        var ids = page.Ids.Where(id => !drafts.Contains(id)).ToArray();
        var here = await Known(db, import, ids, ct);
        var asked = ids.Where(id => !here.Contains(id)).ToArray();
        var read = await Read(reader, session.Token, asked, ct);
        var key = await store.Key(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await MailboxImport.Same(db, import, ct) is not { } row)
        {
            return false;
        }
        var mailbox = await db.Mailboxes.SingleAsync(mailbox => mailbox.Id == import.MailboxId, ct);
        here = await Known(db, import, ids, ct);
        var messages = read.Where(one => !one.Content.Has(EmailRows.Draft)).ToArray();
        // The mailbox lists the newest first, and a conversation begins with its oldest message.
        foreach (var (item, content) in messages.Where(one => !here.Contains(one.Item.Id)).Reverse())
        {
            if (await Save(db, key, mailbox, item, content, ct))
            {
                row.Saved++;
            }
            else
            {
                row.Skipped++;
            }
        }
        row.Found += ids.Length - (read.Length - messages.Length);
        row.Known += ids.Count(here.Contains);
        row.Missing += asked.Length - read.Length;
        MailboxImport.Go(row, page.Next, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static Task<HashSet<string>> Drafts(
        MessagesDbContext db,
        ImportEntry import,
        string[] ids,
        CancellationToken ct
    ) =>
        db
            .Emails.Where(row =>
                row.MailboxId == import.MailboxId && row.DraftId != null && ids.Contains(row.ExternalId!)
            )
            .Select(row => row.ExternalId!)
            .ToHashSetAsync(StringComparer.Ordinal, ct);

    // What is here already, and what waits as new mail.
    private static async Task<HashSet<string>> Known(
        MessagesDbContext db,
        ImportEntry import,
        string[] ids,
        CancellationToken ct
    )
    {
        var account = import.MailboxId.ToString("N");
        var saved = db
            .Emails.Where(row => row.MailboxId == import.MailboxId && ids.Contains(row.ExternalId!))
            .Select(row => row.ExternalId!);
        var waiting = db
            .Receipts.Where(row =>
                row.MailboxId == import.MailboxId
                && row.Account == account
                && row.State == ReceiptEntry.Waiting
                && ids.Contains(row.ExternalId)
            )
            .Select(row => row.ExternalId);
        return await saved.Union(waiting).ToHashSetAsync(StringComparer.Ordinal, ct);
    }

    // In the order of the page. One that is gone is left out.
    private static async Task<(EmailItem Item, EmailContent Content)[]> Read(
        IEmailReader reader,
        string token,
        string[] ids,
        CancellationToken ct
    )
    {
        var found = new (EmailItem, EmailContent)?[ids.Length];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, ids.Length),
            new ParallelOptions { MaxDegreeOfParallelism = MailboxImport.Parallel, CancellationToken = ct },
            async (index, stop) =>
            {
                try
                {
                    var item = await reader.Get(token, ids[index], stop);
                    found[index] = (item, EmailReading.Read(reader, item));
                }
                catch (ApiErrorException error) when (error.Message == "email_missing") { }
            }
        );
        return [.. found.Where(one => one != null).Select(one => one!.Value)];
    }

    // False for a message that is not kept when it arrives either.
    private async Task<bool> Save(
        MessagesDbContext db,
        UserKey key,
        MailboxEntry mailbox,
        EmailItem item,
        EmailContent content,
        CancellationToken ct
    )
    {
        var sent = content.Has(EmailRows.Sent);
        if (IntakeRules.Left(content) != null || (!sent && content.From == mailbox.Address))
        {
            return false;
        }
        var thread = await EmailThreads.Find(db, mailbox.Id, item.ThreadId, ct);
        if (thread == null && !sent && IntakeRules.InCategory(content))
        {
            return false;
        }
        if (!sent && content.From != null && (await threads.Known(db, content.From, ct))?.BlockedUtc != null)
        {
            return false;
        }
        // DayByDay sent it, and the check of its own sending finds it.
        if (content.Reference is { } own && await db.Emails.AnyAsync(row => row.Id == own, ct))
        {
            return false;
        }
        var time = content.Utc ?? clock.GetUtcNow();
        List<ParticipantEntry> people =
            sent ? await threads.People(db, key, content.Headers, content.Names, mailbox.Address, ct)
            : content is { Nature: EmailEntry.Person, From: not null }
                ? [await threads.Person(db, key, content.From, content.Name, ct)]
            : [];
        var alone = sent && IntakeRules.IsToSelf(content.Headers, mailbox.Address);
        thread ??= threads.Begin(
            db,
            key,
            mailbox.Id,
            item.ThreadId,
            content.Headers.Subject,
            people.FirstOrDefault(),
            alone,
            time
        );
        var message = new MessageEntry
        {
            Id = Guid.NewGuid(),
            UserId = db.UserScope,
            Channel = MessageChannels.Email,
            Direction = sent ? MessageEntry.Out : MessageEntry.In,
            Leg = alone ? MessageEntry.Owner : MessageEntry.Participant,
            Kind = sent ? MessageEntry.Text : MessageEntry.Answer,
            Body = "",
            State = sent ? MessageStates.Sent : MessageStates.Received,
            Currency = "",
            Source = EmailRows.Mailbox,
            Version = 1,
            CreatedUtc = time,
            UpdatedUtc = clock.GetUtcNow(),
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
        await threads.Join(db, thread, people, told: sent ? time : null, ct);
        threads.Earlier(thread, time, sent);
        await outcomes.Set(
            db,
            message,
            MessageStages.Intake,
            MessageResults.Skipped,
            OutcomeEntry.Rule,
            EmailReasons.Earlier,
            null,
            ct
        );
        await db.SaveChangesAsync(ct);
        return true;
    }
}
