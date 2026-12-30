using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxDrafts;
using DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxMessages;
using DayByDay.Messages.Business.Conversation.Email.Commands.LinkMailboxRecords;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.RunMailboxImport;

// Every page is one step, and the row of the import says where the next one begins. A mailbox that cannot be reached is asked
// again later, also days later, when the user connects the same account again.
internal sealed class RunMailboxImportCommandHandler(
    MessageStore store,
    ISender sender,
    ILogger<RunMailboxImportCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<RunMailboxImportCommand, bool>
{
    private const int MaxFailures = 20;
    private static readonly TimeSpan Claim = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(2);

    public async Task<bool> Handle(RunMailboxImportCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var now = clock.GetUtcNow();
        if (
            await db
                .Imports.Where(row =>
                    row.Id == command.ImportId
                    && (row.State == ImportEntry.Waiting || row.State == ImportEntry.Running)
                    && row.NextUtc <= now
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, ImportEntry.Running)
                            .SetProperty(row => row.NextUtc, now + Claim),
                    ct
                ) == 0
        )
        {
            return false;
        }
        var import = await db.Imports.AsNoTracking().SingleAsync(row => row.Id == command.ImportId, ct);
        if (import.UntilUtc == null && !await Bound(db, import, ct))
        {
            // New mail is looked at first.
            await Later(db, import.Id, now + Soon, ct);
            return false;
        }
        try
        {
            await sender.Send(Step(import), ct);
            await db
                .Imports.Where(row => row.Id == import.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Failures, 0).SetProperty(row => row.Error, (string?)null),
                    ct
                );
            await Later(db, import.Id, clock.GetUtcNow() + Soon, ct);
            return true;
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("A page of earlier mail was not read ({Reason}).", error.Message);
            await Fail(db, import, error.Message, ct);
            return false;
        }
    }

    // The three parts in their order. Each one moves the row on.
    private static IRequest<bool> Step(ImportEntry import) =>
        import.Phase switch
        {
            ImportEntry.Messages => new CopyMailboxMessagesCommand(import.Id),
            ImportEntry.Drafts => new CopyMailboxDraftsCommand(import.Id),
            _ => new LinkMailboxRecordsCommand(import.Id),
        };

    // Earlier mail ends where the look at new mail began. False as long as nobody looked since the user asked for this.
    private static async Task<bool> Bound(MessagesDbContext db, ImportEntry import, CancellationToken ct) =>
        await db
            .Imports.Where(row =>
                row.Id == import.Id
                && db.Mailboxes.Any(mailbox =>
                    mailbox.Id == row.MailboxId && mailbox.CheckedUtc >= row.CreatedUtc
                )
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(
                        row => row.UntilUtc,
                        row =>
                            db.Mailboxes.Where(mailbox => mailbox.Id == row.MailboxId)
                                .Select(mailbox => mailbox.CheckedUtc)
                                .Single()
                    ),
                ct
            ) == 1;

    private static Task Later(MessagesDbContext db, Guid id, DateTimeOffset next, CancellationToken ct) =>
        db
            .Imports.Where(row => row.Id == id && row.State == ImportEntry.Running)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NextUtc, next), ct);

    // An account that is not connected can come back any day. Everything else that goes on failing ends the import, and what
    // it copied stays. The mailbox does not know an old place for ever, and then the part begins anew.
    private async Task Fail(MessagesDbContext db, ImportEntry import, string reason, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var now = clock.GetUtcNow();
        if (await MailboxImport.Active(db, import.MailboxId, ct) is { } row && row.Id == import.Id)
        {
            var away = reason is "email_disconnected" or "provider_reconnect" or "email_denied";
            row.Failures = away ? row.Failures : row.Failures + 1;
            row.Error = reason;
            row.Cursor = reason == "invalid_message" ? null : row.Cursor;
            row.NextUtc = now + (away ? TimeSpan.FromMinutes(15) : RetryRules.AfterFailure(row.Failures));
            row.UpdatedUtc = now;
            if (row.Failures >= MaxFailures)
            {
                MailboxImport.Finish(row, ImportEntry.Failed, now);
            }
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }
}
