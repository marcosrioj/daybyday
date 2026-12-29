using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.AskBySms;

// The question waits in the conversation and the owner is told on their own phone, with a code that only that phone can use.
// The words are passed to the owner alone and are never read as a command again.
internal sealed class AskBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsNotices notices,
    SmsHistory history
) : IRequestHandler<AskBySmsCommand, bool>
{
    public async Task<bool> Handle(AskBySmsCommand command, CancellationToken ct)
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
        receipts.Keep(db, letter, MessageEntry.Ask, MessageEntry.Participant, thread, participant!.Id);
        thread.Unread++;
        thread.NeedsReview = true;
        await notices.Add(
            db,
            letter.Key,
            match.Route,
            thread,
            match.Item,
            participant,
            letter.Command!.Text,
            letter.Receipt.Id,
            ct
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_ask", match.Item, "Text message", null, "A participant asked a question");
        return true;
    }
}
