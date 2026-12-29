using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ReplySmsThread;

// Answers the participant of one conversation. The participant, the item and the number come from the conversation and never
// from the caller. Without the approval of exactly this message nothing is sent and the answer shows it.
internal sealed class ReplySmsThreadCommandHandler(
    SmsStore store,
    SmsThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    SmsHistory history
) : IRequestHandler<ReplySmsThreadCommand, SmsSendResultDto>
{
    public async Task<SmsSendResultDto> Handle(ReplySmsThreadCommand command, CancellationToken ct)
    {
        var text = SmsComposer.CheckText(command.Request.Text, required: true);
        var approval = command.Request.Approval ?? "";
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("sms_conversation_missing", 404);
        var once = outbox.Approved(approval, thread.Id, text);
        if (await outbox.Sent(db, key, once, ct) is { } sent)
        {
            return sent;
        }
        var letter = await drafts.Answer(db, key, thread, text, ct);
        var preview = composer.Preview(letter);
        SmsComposer.Check(preview, approval);
        var current = await threads.Open(db, key, letter.Route!, letter.Item, letter.Participant, ct);
        if (current.Id != thread.Id)
        {
            throw SmsComposer.Blocked("closed");
        }
        var message = await outbox.Send(db, key, letter.Route!, thread, letter, once, null, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "sms_reply",
            letter.Item,
            "Text message",
            null,
            "Answer queued for a participant"
        );
        return new(message.Id, thread.Id, message.State, preview);
    }
}
