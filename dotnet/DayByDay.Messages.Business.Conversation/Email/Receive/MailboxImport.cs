using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Receive;

// Where the copying of earlier mail is. The row holds the place to go on, and it is saved together with the messages before
// it, so a stop at any moment neither loses nor doubles one. The caller holds the lock of the user and saves.
internal static class MailboxImport
{
    // Messages of one page. The next page waits for the next run of the worker, so other work has its turn in between.
    public const int Page = 50;

    // How many messages are read at the same time.
    public const int Parallel = 5;

    // The import of a mailbox that is not over, or null.
    public static Task<ImportEntry?> Active(MessagesDbContext db, Guid mailbox, CancellationToken ct) =>
        db.Imports.SingleOrDefaultAsync(
            row =>
                row.MailboxId == mailbox
                && (row.State == ImportEntry.Waiting || row.State == ImportEntry.Running),
            ct
        );

    // The import again after its page was read. Null when the user cancelled it meanwhile, or when it began anew.
    public static Task<ImportEntry?> Same(MessagesDbContext db, ImportEntry read, CancellationToken ct) =>
        db.Imports.SingleOrDefaultAsync(
            row =>
                row.Id == read.Id
                && row.State == ImportEntry.Running
                && row.Phase == read.Phase
                && row.Cursor == read.Cursor
                && row.UntilUtc == read.UntilUtc,
            ct
        );

    // The place after a page. Without one the next part begins, and after the last part the import is done.
    public static void Go(ImportEntry row, string? cursor, DateTimeOffset now)
    {
        row.Cursor = cursor;
        row.UpdatedUtc = now;
        row.Version++;
        if (cursor != null)
        {
            return;
        }
        switch (row.Phase)
        {
            case ImportEntry.Messages:
                row.Phase = ImportEntry.Drafts;
                break;
            case ImportEntry.Drafts:
                row.Phase = ImportEntry.Records;
                break;
            default:
                Finish(row, ImportEntry.Done, now);
                break;
        }
    }

    public static void Finish(ImportEntry row, string state, DateTimeOffset now)
    {
        row.State = state;
        row.NextUtc = null;
        row.FinishedUtc = now;
        row.UpdatedUtc = now;
        row.Version++;
    }
}
