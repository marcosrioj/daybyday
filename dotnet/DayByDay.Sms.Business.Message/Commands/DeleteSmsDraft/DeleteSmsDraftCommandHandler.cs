using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.DeleteSmsDraft;

// A draft that nobody sent leaves nothing behind. A conversation that holds no other message goes with it.
internal sealed class DeleteSmsDraftCommandHandler(SmsStore store, SmsHistory history)
    : IRequestHandler<DeleteSmsDraftCommand, bool>
{
    public async Task<bool> Handle(DeleteSmsDraftCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var draft = await SmsDrafts.Find(db, command.Id, ct);
        var thread = draft.ConversationId;
        db.Messages.Remove(draft);
        await db.SaveChangesAsync(ct);
        await db
            .Conversations.Where(row =>
                row.Id == thread
                && !db.Messages.Any(item => item.ConversationId == row.Id)
                && !db.Codes.Any(code => code.ConversationId == row.Id)
            )
            .ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_draft_delete", "Text message", "Draft for a participant", "Deleted");
        return true;
    }
}
