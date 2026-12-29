using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.AnswerBySms;

// Writing it on the verified phone, with the code of one question, is the approval to send these words to the participant
// who asked, from the same number. When something keeps the answer from being sent, it waits as a draft in the conversation.
internal sealed class AnswerBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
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
        var (match, problem) = await receipts.Find(db, letter, MessageEntry.Owner, CodeEntry.Answer, ct);
        problem ??= await receipts.OwnerProblem(db, letter, match!, ct);
        var thread = match?.Thread;
        var participant =
            problem == null
                ? await db.Participants.SingleOrDefaultAsync(
                    row => row.Id == thread!.ParticipantId && row.RemovedUtc == null,
                    ct
                )
                : null;
        if (problem == null && participant == null)
        {
            problem = "phone_changed";
        }
        if (problem != null || !await receipts.Use(db, letter, match!, ct))
        {
            await receipts.Review(db, letter, problem ?? "used_code", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        receipts.Keep(db, letter, MessageEntry.Reply, MessageEntry.Owner, thread, null);
        var text = SegmentRules.Clean(letter.Command!.Text);
        var answer = await composer.Open(
            db,
            letter.Key,
            match!.Item,
            participant!,
            thread,
            text,
            false,
            letter.Receipt.Id.ToString("N"),
            ct
        );
        var preview = composer.Preview(answer);
        if (preview.Problem is { } reason)
        {
            outbox.Draft(db, letter.Key, thread!, answer, reason);
        }
        else
        {
            await outbox.Send(
                db,
                letter.Key,
                match.Route,
                thread!,
                answer,
                $"reply:{letter.Receipt.Id:N}",
                null,
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            preview.Problem == null ? "sms_reply" : "sms_draft_create",
            match.Item,
            "Text message",
            null,
            preview.Problem == null ? "Answer queued for a participant" : "Answer saved as a draft"
        );
        return true;
    }
}
