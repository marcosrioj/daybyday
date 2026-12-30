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

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReplySms;

// Answers the participant of one conversation. The participant, the item and the number come from the conversation and never
// from the caller. Without the approval of exactly this message nothing is sent, and the answer shows it.
internal sealed class ReplySmsCommandHandler(
    SmsStore store,
    MessageThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    MessageHistory history
) : IRequestHandler<ReplySmsCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(ReplySmsCommand command, CancellationToken ct)
    {
        var text = SmsComposer.CheckText(command.Request.Text, required: true);
        if (command.Request.Email != null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "email",
                "A text message has no copies, quotes or files. Leave email out."
            );
        }
        var approval = command.Request.Approval ?? "";
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.ThreadId, ct)
            ?? throw new ApiErrorException("message_thread_missing", 404);
        var once = outbox.Approved(approval, thread.Id, text);
        if (!command.Request.Preview && await outbox.Sent(db, key, once, ct) is { } sent)
        {
            return sent;
        }
        var letter = await drafts.Answer(db, key, thread, text, ct);
        var preview = composer.Preview(letter);
        if (command.Request.Preview)
        {
            return new(null, thread.Id, MessageStates.Draft, null, new(MessageChannels.Sms, preview, null));
        }
        SmsComposer.Check(preview, approval);
        await threads.Continue(db, key, letter.Route!, thread, letter.Item, ct);
        var message = outbox.Send(db, key, letter.Route!, thread, letter, once);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_reply",
            letter.Item,
            "Text message",
            null,
            "Answer queued for a participant"
        );
        return new(message.Id, thread.Id, message.State, null, new(MessageChannels.Sms, preview, null));
    }
}
