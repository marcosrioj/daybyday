using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ConfirmBySms;

// It marks the conversation and tells the owner. The appointment itself never changes because of a text message.
internal sealed class ConfirmBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsNotices notices,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<ConfirmBySmsCommand, bool>
{
    public async Task<bool> Handle(ConfirmBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        ParticipantEntry? participant = null;
        var (match, problem) = await receipts.Find(
            db,
            letter,
            MessageEntry.Participant,
            CodeEntry.Invite,
            ct
        );
        if (match != null)
        {
            (participant, problem) = await receipts.Guest(db, letter, match, ct);
        }
        if (problem != null || !await receipts.Use(db, letter, match!, ct))
        {
            await receipts.Review(db, letter, problem ?? "used_code", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        var thread = match!.Thread;
        receipts.Keep(db, letter, MessageEntry.Confirm, MessageEntry.Participant, thread, participant!.Id);
        thread.ConfirmedUtc = clock.GetUtcNow();
        thread.Unread++;
        await notices.Add(
            db,
            letter.Key,
            match.Route,
            thread,
            match.Item,
            participant,
            null,
            letter.Receipt.Id,
            ct
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_confirm", match.Item, "Text message", null, "A participant confirmed");
        return true;
    }
}
