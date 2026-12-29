using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.UpdateSmsDraft;

// Another text is another message, so an approval of the earlier one no longer counts.
internal sealed class UpdateSmsDraftCommandHandler(
    SmsStore store,
    SmsComposer composer,
    SmsDrafts drafts,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<UpdateSmsDraftCommand, SmsDraftResultDto>
{
    public async Task<SmsDraftResultDto> Handle(UpdateSmsDraftCommand command, CancellationToken ct)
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
            "sms_draft_update",
            letter.Item,
            "Text message",
            "Draft for a participant",
            "Draft changed"
        );
        return new(
            draft.Id,
            draft.ConversationId!.Value,
            letter.Participant.Id,
            draft.Version,
            composer.Preview(letter)
        );
    }
}
