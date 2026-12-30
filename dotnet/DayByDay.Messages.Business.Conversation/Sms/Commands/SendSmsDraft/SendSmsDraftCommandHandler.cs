using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.SendSmsDraft;

// Sends exactly what the person approved. The approval names the text, the item and the phone, so when one of them changed
// in the meantime nothing goes out and the caller gets the new message to approve. The same approval again answers with the
// message that it already sent.
internal sealed class SendSmsDraftCommandHandler(
    SmsStore store,
    MessageThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    MessageHistory history
) : IRequestHandler<SendSmsDraftCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(SendSmsDraftCommand command, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var draft = await db.Messages.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("message_draft_missing", 404);
        var once = SmsOutbox.Approved(command.Approval, draft.Id);
        if (draft.State != MessageStates.Draft)
        {
            return await outbox.Sent(db, key, once, ct)
                ?? throw new ApiErrorException("message_draft_sent", 409);
        }
        var letter = await drafts.Open(db, key, draft, ct);
        var preview = composer.Preview(letter);
        SmsComposer.Check(preview, command.Approval);
        // The conversation takes the present title and time of the item.
        var thread = letter.Thread!;
        await threads.Continue(db, key, letter.Route!, thread, letter.Item, ct);
        draft.NeedsReview = false;
        draft.Version++;
        var message = outbox.Send(db, key, letter.Route!, thread, letter, once, draft);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("messages_send", letter.Item, "Text message", null, "Queued for a participant");
        return new(message.Id, thread.Id, message.State, null, new(MessageChannels.Sms, preview, null));
    }
}
