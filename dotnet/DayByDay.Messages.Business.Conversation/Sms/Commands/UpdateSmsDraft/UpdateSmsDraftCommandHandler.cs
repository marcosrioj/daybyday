using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.UpdateSmsDraft;

// Another text is another message, so an approval of the earlier one no longer counts.
internal sealed class UpdateSmsDraftCommandHandler(
    SmsStore store,
    SmsComposer composer,
    SmsDrafts drafts,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<UpdateSmsDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(UpdateSmsDraftCommand command, CancellationToken ct)
    {
        var text = SmsComposer.CheckText(command.Request.Text, required: false);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var draft = await SmsDrafts.Find(db, command.Id, ct);
        if (draft.Version != command.Request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        draft.Body = key.SealBody(draft.Id, text);
        draft.IncludeTitle = command.Request.IncludeTitle;
        draft.Version++;
        draft.UpdatedUtc = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        var letter = await drafts.Open(db, key, draft, ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_draft_update",
            letter.Item,
            "Text message",
            "Draft for a participant",
            "Draft changed"
        );
        return new(
            draft.Id,
            draft.ConversationId!.Value,
            draft.ParticipantId,
            draft.Version,
            new(MessageChannels.Sms, composer.Preview(letter), null)
        );
    }
}
