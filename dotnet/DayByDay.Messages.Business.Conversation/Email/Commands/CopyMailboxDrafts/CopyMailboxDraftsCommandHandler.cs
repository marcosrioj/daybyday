using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxDrafts;

// A draft stays in the mailbox, and here it becomes one like every other. Without the permission to change mail nothing could be
// done with it, so none is copied then.
internal sealed class CopyMailboxDraftsCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailDrafts drafts,
    TimeProvider clock
) : IRequestHandler<CopyMailboxDraftsCommand, bool>
{
    public async Task<bool> Handle(CopyMailboxDraftsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var import = await db.Imports.AsNoTracking().SingleAsync(row => row.Id == command.ImportId, ct);
        var session = await mailboxes.Open(import.MailboxId, ct)
            ?? throw new ApiErrorException("email_disconnected");
        var able = session is { CanManage: true, Provider: IEmailDrafts and IEmailReader };
        var page = able ? await List(session, import, ct) : new([], null, 0);
        var here = await Known(db, import, page.Ids, ct);
        var asked = page.Ids.Where(id => !here.Contains(id)).ToArray();
        var read = await Read(session, asked, ct);
        var key = await store.Key(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await MailboxImport.Same(db, import, ct) is not { } row)
        {
            return false;
        }
        var mailbox = await db.Mailboxes.SingleAsync(mailbox => mailbox.Id == import.MailboxId, ct);
        here = await Known(db, import, page.Ids, ct);
        foreach (var (name, item, content) in read.Where(one => !here.Contains(one.Name)))
        {
            await drafts.Adopt(db, key, mailbox, name, item, content, ct);
            await db.SaveChangesAsync(ct);
            row.Saved++;
        }
        row.Found += page.Ids.Length;
        row.Known += page.Ids.Count(here.Contains);
        row.Missing += asked.Length - read.Length;
        MailboxImport.Go(row, page.Next, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static Task<EmailIdPage> List(EmailSession session, ImportEntry import, CancellationToken ct) =>
        session
            .Use<IEmailDrafts>()
            .Drafts(
                session.Token,
                session.Use<IEmailReader>().Query(new(Since: import.SinceUtc, Before: import.UntilUtc)),
                import.Cursor,
                MailboxImport.Page,
                ct
            );

    private static Task<HashSet<string>> Known(
        MessagesDbContext db,
        ImportEntry import,
        string[] names,
        CancellationToken ct
    ) =>
        db
            .Emails.Where(row => row.MailboxId == import.MailboxId && names.Contains(row.DraftId!))
            .Select(row => row.DraftId!)
            .ToHashSetAsync(StringComparer.Ordinal, ct);

    // One that is gone is left out.
    private static async Task<(string Name, EmailItem Item, EmailContent Content)[]> Read(
        EmailSession session,
        string[] names,
        CancellationToken ct
    )
    {
        var found = new (string, EmailItem, EmailContent)?[names.Length];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, names.Length),
            new ParallelOptions { MaxDegreeOfParallelism = MailboxImport.Parallel, CancellationToken = ct },
            async (index, stop) =>
            {
                try
                {
                    var draft = await session
                        .Use<IEmailDrafts>()
                        .GetDraft(session.Token, names[index], full: true, stop);
                    found[index] = (
                        names[index],
                        draft.Message!,
                        EmailReading.Read(session.Use<IEmailReader>(), draft.Message!)
                    );
                }
                catch (ApiErrorException error) when (error.Message == "email_missing") { }
            }
        );
        return [.. found.Where(one => one != null).Select(one => one!.Value)];
    }
}
