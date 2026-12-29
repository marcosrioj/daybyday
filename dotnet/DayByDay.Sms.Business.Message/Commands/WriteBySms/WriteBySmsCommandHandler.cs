using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.WriteBySms;

// The words wait in the conversation and the owner is told on their own phone. They go to the owner alone and are never read
// as a command of the owner. A confirmation marks the conversation. The appointment itself never changes because of a text.
internal sealed class WriteBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsItems items,
    SmsThreads threads,
    SmsNotices notices,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<WriteBySmsCommand, bool>
{
    public async Task<bool> Handle(WriteBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var now = clock.GetUtcNow();
        var thread = await db.Conversations.SingleOrDefaultAsync(
            row =>
                row.Id == command.Target.ThreadId
                && row.State == ConversationEntry.Open
                && row.ExpiresUtc > now,
            ct
        );
        var participant =
            thread == null
                ? null
                : await db.Participants.SingleOrDefaultAsync(
                    row =>
                        row.Id == thread.ParticipantId
                        && row.Digest == letter.Receipt.Sender
                        && row.RemovedUtc == null,
                    ct
                );
        if (thread == null || participant == null)
        {
            await receipts.Review(db, letter, "closed", null, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        var item = await threads.About(db, thread, ct);
        // Nobody confirms a time that the last message did not tell them, or something else that the user linked.
        var confirms = command.Confirms && item != null && items.Facts(item) == thread.Facts;
        receipts.Keep(
            db,
            letter,
            confirms ? MessageEntry.Confirm : MessageEntry.Answer,
            MessageEntry.Participant,
            thread,
            participant.Id,
            letter.Payload.Files > 0 ? "file" : null,
            command.Target.Read
        );
        SmsThreads.Extend(thread, now);
        thread.Unread++;
        if (confirms)
        {
            thread.ConfirmedUtc = now;
        }
        else
        {
            thread.NeedsReview = true;
        }
        if (await store.Current(db, ct) is { } route)
        {
            await notices.Add(db, letter, route, thread, participant, confirms, ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (item != null)
        {
            await history.Record(
                confirms ? "sms_confirm" : "sms_answer",
                item,
                "Text message",
                null,
                confirms ? "A participant confirmed" : "A participant wrote"
            );
        }
        return true;
    }
}
