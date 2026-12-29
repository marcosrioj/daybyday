using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.NoteBySms;

// Keeps the text among the owner's own notes, where OpenAI looks for a task or an event in it next. The words go to nobody
// else.
internal sealed class NoteBySmsCommandHandler(SmsStore store, SmsReceipts receipts, SmsThreads threads)
    : IRequestHandler<NoteBySmsCommand, bool>
{
    public async Task<bool> Handle(NoteBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var (_, route, problem) = await receipts.Allowed(db, letter, ct);
        if (problem != null)
        {
            await receipts.Review(db, letter, problem, null, ct);
        }
        else
        {
            var thread = await threads.OpenFree(db, letter.Key, route!, null, ct);
            receipts.Keep(db, letter, MessageEntry.Note, MessageEntry.Owner, thread, null);
            SmsThreads.Extend(thread, letter.Receipt.CreatedUtc);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
