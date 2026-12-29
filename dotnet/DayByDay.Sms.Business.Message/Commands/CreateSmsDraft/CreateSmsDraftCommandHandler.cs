using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsDraft;

// Saves a message to one participant about one real task or event, and says what it would look like. Nothing is sent, also
// when nothing keeps it from being sent.
internal sealed class CreateSmsDraftCommandHandler(
    SmsStore store,
    SmsItems items,
    SmsThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    SmsHistory history
) : IRequestHandler<CreateSmsDraftCommand, SmsDraftResultDto>
{
    public async Task<SmsDraftResultDto> Handle(CreateSmsDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var text = SmsComposer.CheckText(request.Text, required: false);
        var item = await items.Get(request.ItemKind, request.ItemId, ct);
        if (item.Series)
        {
            throw new ApiErrorException("sms_occurrence_required", 409);
        }
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var participant = await SmsDrafts.Participant(db, request.ParticipantId, ct);
        var route = await store.Current(db, ct) ?? throw new ApiErrorException("sms_number_required", 409);
        if (await db.Messages.CountAsync(row => row.State == SmsStates.Draft, ct) >= SmsLimits.MaxDrafts)
        {
            throw new ApiErrorException("sms_draft_limit", 409);
        }
        var thread = await threads.Open(db, key, route, item, participant, ct);
        var letter = await composer.Open(
            db,
            key,
            item,
            participant,
            thread,
            text,
            request.IncludeTitle,
            "",
            ct
        );
        var draft = outbox.Draft(db, key, thread, letter, null);
        await db.SaveChangesAsync(ct);
        var preview = composer.Preview(await drafts.Open(db, key, draft, ct));
        await transaction.CommitAsync(ct);
        await history.Record("sms_draft_create", item, "Text message", null, "Draft for a participant");
        return new(draft.Id, thread.Id, draft.Version, preview);
    }
}
