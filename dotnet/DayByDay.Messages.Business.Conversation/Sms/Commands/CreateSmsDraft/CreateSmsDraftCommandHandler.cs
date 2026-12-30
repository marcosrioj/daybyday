using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CreateSmsDraft;

// Saves a message to one person about one real task or event, and says what it would look like. A number is enough for a new
// person, who joins the list together with the draft or not at all. Nothing is sent, also when nothing keeps it from being
// sent.
internal sealed class CreateSmsDraftCommandHandler(
    SmsStore store,
    PlannerItems items,
    SmsNumbers numbers,
    MessageThreads threads,
    SmsComposer composer,
    SmsOutbox outbox,
    SmsDrafts drafts,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<CreateSmsDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(CreateSmsDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.ParticipantId != null && request.Number != null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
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
            throw new ApiErrorException("message_occurrence_required", 409);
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
        if (
            await db.Messages.CountAsync(
                row => row.Channel == MessageChannels.Sms && row.State == MessageStates.Draft,
                ct
            ) >= SmsLimits.MaxDrafts
        )
        {
            throw new ApiErrorException("message_draft_limit", 409);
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
        await history.Record("messages_draft_create", item, "Text message", null, "Draft for a participant");
        return new(
            draft.Id,
            thread.Id,
            thread.ParticipantId,
            draft.Version,
            new(MessageChannels.Sms, preview, null)
        );
    }

    // Finds the person with this number or adds them, and says what that changed on the list. It says nothing about whether
    // a message to them is allowed.
    private async Task<(ParticipantEntry, (string Action, string? Before, string After)?)> Person(
        MessagesDbContext db,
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
        var active = db.Participants.Where(row =>
            row.Channel == MessageChannels.Sms && row.RemovedUtc == null
        );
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
            return (known, ("messages_person_update", "Saved", "Name added"));
        }
        if (await active.CountAsync(ct) >= SmsLimits.MaxParticipants)
        {
            throw new ApiErrorException("message_participant_limit", 409);
        }
        var id = Guid.NewGuid();
        var added = new ParticipantEntry
        {
            Id = id,
            UserId = db.UserScope,
            Channel = MessageChannels.Sms,
            Name = key.SealName(id, name),
            Address = key.SealAddress(id, number),
            Digest = recipient,
            Language = language,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Participants.Add(added);
        await db.SaveChangesAsync(ct);
        return (added, ("messages_person_create", null, "Added"));
    }
}
