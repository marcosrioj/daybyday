using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsDraft;

// Saves a message to one person about one real task or event, and says what it would look like. A number is enough for a new
// person, who joins the list together with the draft or not at all. Nothing is sent, also when nothing keeps it from being
// sent.
internal sealed class CreateSmsDraftCommandHandler(
    SmsStore store,
    SmsItems items,
    SmsNumbers numbers,
    SmsThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<CreateSmsDraftCommand, SmsDraftResultDto>
{
    public async Task<SmsDraftResultDto> Handle(CreateSmsDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.ParticipantId != null && request.Number != null)
        {
            throw ApiErrorException.Rejected(
                "invalid_sms",
                "number",
                "Use participantId or number, not both."
            );
        }
        var text = SmsComposer.CheckText(request.Text, required: false);
        var name = ParticipantRules.Name(request.Name);
        var language = ParticipantRules.Language(request.Language ?? WordingRules.English);
        var item = await items.Get(request.ItemKind, request.ItemId, ct);
        if (item.Series)
        {
            throw new ApiErrorException("sms_occurrence_required", 409);
        }
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var number = request.Number == null ? null : await numbers.Read(db, request.Number, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var (participant, listed) =
            number == null
                ? (await SmsDrafts.Participant(db, request.ParticipantId, ct), null)
                : await Person(db, key, number, name, language, ct);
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
        if (listed is { } change)
        {
            await history.Record(change.Action, "Participant", change.Before, change.After);
        }
        await history.Record("sms_draft_create", item, "Text message", null, "Draft for a participant");
        return new(draft.Id, thread.Id, participant.Id, draft.Version, preview);
    }

    // Finds the person with this number or adds them, and says what that changed on the list. It says nothing about whether
    // a message to them is allowed.
    private async Task<(ParticipantEntry, (string Action, string? Before, string After)?)> Person(
        SmsDbContext db,
        UserKey key,
        string number,
        string name,
        string language,
        CancellationToken ct
    )
    {
        var recipient = store.Digest(number);
        if ((await store.Phone(db, ct))?.Digest == recipient)
        {
            throw new ApiErrorException("sms_own_number", 409);
        }
        var now = clock.GetUtcNow();
        var active = db.Participants.Where(row => row.RemovedUtc == null);
        if (await active.SingleOrDefaultAsync(row => row.Digest == recipient, ct) is { } known)
        {
            // Somebody who has a name keeps it. The list is the place to change it.
            if (name.Length == 0 || known.Name.Length > 0)
            {
                return (known, null);
            }
            known.Name = key.SealName(known.Id, name);
            known.Version++;
            known.UpdatedUtc = now;
            await db.SaveChangesAsync(ct);
            return (known, ("sms_participant_update", "Saved", "Name added"));
        }
        if (await active.CountAsync(ct) >= SmsLimits.MaxParticipants)
        {
            throw new ApiErrorException("sms_participant_limit", 409);
        }
        var id = Guid.NewGuid();
        var added = new ParticipantEntry
        {
            Id = id,
            UserId = db.UserScope,
            Name = key.SealName(id, name),
            Number = key.SealNumber(id, number),
            Digest = recipient,
            Language = language,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Participants.Add(added);
        await db.SaveChangesAsync(ct);
        return (added, ("sms_participant_create", null, "Added"));
    }
}
