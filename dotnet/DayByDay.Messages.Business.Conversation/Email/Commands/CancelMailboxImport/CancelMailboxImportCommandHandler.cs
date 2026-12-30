using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CancelMailboxImport;

// A page that is being read at this moment is not saved any more.
internal sealed class CancelMailboxImportCommandHandler(
    MessageStore store,
    EmailHistory history,
    TimeProvider clock
) : IRequestHandler<CancelMailboxImportCommand, bool>
{
    public async Task<bool> Handle(CancelMailboxImportCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var import = await MailboxImport.Active(db, command.AccountId, ct)
            ?? throw new ApiErrorException("email_import_missing", 404);
        MailboxImport.Finish(import, ImportEntry.Cancelled, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_import_cancel",
            EmailHistory.Target,
            [new("Earlier mail", $"{import.Saved} messages copied", "Stopped")]
        );
        return true;
    }
}
