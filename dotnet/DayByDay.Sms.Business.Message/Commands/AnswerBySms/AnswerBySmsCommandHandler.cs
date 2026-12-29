using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.AnswerBySms;

// Writing it on the verified phone is the approval to send these words to the participant of the conversation, from the same
// number. When something keeps the answer from being sent, it waits as a draft in the conversation.
internal sealed class AnswerBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsNotices notices,
    SmsThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsHistory history
) : IRequestHandler<AnswerBySmsCommand, bool>
{
    public async Task<bool> Handle(AnswerBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var (match, problem) = await receipts.Find(db, letter, command.Target, ct);
        var participant =
            match == null
                ? null
                : await db.Participants.SingleOrDefaultAsync(
                    row => row.Id == match.Thread.ParticipantId && row.RemovedUtc == null,
                    ct
                );
        if (match != null && participant == null)
        {
            problem = "participant_removed";
        }
        if (problem != null)
        {
            await receipts.Review(db, letter, problem, match?.Thread, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        // The user may have moved the appointment before they answered. The conversation goes on about the present time.
        var thread = match!.Thread;
        await threads.Continue(db, letter.Key, match.Route, thread, match.Item, ct);
        receipts.Keep(
            db,
            letter,
            MessageEntry.Reply,
            MessageEntry.Owner,
            thread,
            null,
            read: command.Target.Read
        );
        var answer = await composer.Open(
            db,
            letter.Key,
            match.Item,
            participant!,
            thread,
            SegmentRules.Clean(command.Words),
            false,
            letter.Receipt.Id.ToString("N"),
            ct
        );
        var kept = composer.Preview(answer).Problem;
        if (kept != null)
        {
            outbox.Draft(db, letter.Key, thread, answer, kept);
        }
        else
        {
            outbox.Send(db, letter.Key, match.Route, thread, answer, $"reply:{letter.Receipt.Id:N}");
        }
        if (kept != null || command.Target.Chosen)
        {
            await notices.Answer(
                db,
                letter.Key,
                letter.Receipt.Id,
                match.Route,
                match.Phone,
                thread,
                (introduce, titles) =>
                    kept != null
                        ? WordingRules.Nothing(introduce)
                        : WordingRules.Passed(
                            SmsNotices.When(thread, match.Phone),
                            SmsNotices.Name(letter.Key, participant!),
                            titles
                        ),
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            kept == null ? "sms_reply" : "sms_draft_create",
            match.Item,
            "Text message",
            null,
            kept == null ? "Answer queued for a participant" : "Answer saved as a draft"
        );
        return true;
    }
}
