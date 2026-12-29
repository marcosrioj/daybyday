using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.SendSmsDraft;

// Sends exactly what the person approved. The approval names the text, the item and the phone, so when one of them changed
// in the meantime nothing goes out and the caller gets the new message to approve. The same approval again answers with the
// message that it already sent.
internal sealed class SendSmsDraftCommandHandler(
    SmsStore store,
    SmsThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    SmsHistory history
) : IRequestHandler<SendSmsDraftCommand, SmsSendResultDto>
{
    public async Task<SmsSendResultDto> Handle(SendSmsDraftCommand command, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var draft = await db.Messages.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("sms_draft_missing", 404);
        var once = SmsOutbox.Approved(command.Approval, draft.Id);
        if (draft.State != SmsStates.Draft)
        {
            return await outbox.Sent(db, key, once, ct) ?? throw new ApiErrorException("sms_draft_sent", 409);
        }
        var letter = await drafts.Open(db, key, draft, ct);
        var preview = composer.Preview(letter);
        SmsComposer.Check(preview, command.Approval);
        // The conversation takes the present title and time of the item.
        var thread = await threads.Open(db, key, letter.Route!, letter.Item, letter.Participant, ct);
        if (thread.Id != draft.ConversationId)
        {
            throw SmsComposer.Blocked("closed");
        }
        draft.NeedsReview = false;
        draft.Version++;
        var message = await outbox.Send(db, key, letter.Route!, thread, letter, once, draft, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_send", letter.Item, "Text message", null, "Queued for a participant");
        return new(message.Id, thread.Id, message.State, preview);
    }
}
