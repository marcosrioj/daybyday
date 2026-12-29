using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Opens a letter from what is saved, for a preview, a change and a send, so that all of them see the same.
internal sealed class SmsDrafts(SmsThreads threads, SmsComposer composer)
{
    public static async Task<ParticipantEntry> Participant(SmsDbContext db, Guid? id, CancellationToken ct) =>
        await db.Participants.SingleOrDefaultAsync(row => row.Id == id && row.RemovedUtc == null, ct)
        ?? throw new ApiErrorException("sms_participant_missing", 404);

    // A draft that can still change. What was sent stays as it is.
    public static async Task<MessageEntry> Find(SmsDbContext db, Guid id, CancellationToken ct)
    {
        var message = await db.Messages.SingleOrDefaultAsync(
            row => row.Id == id && row.Direction == MessageEntry.Out && row.Leg == MessageEntry.Participant,
            ct
        ) ?? throw new ApiErrorException("sms_draft_missing", 404);
        return message.State == SmsStates.Draft
            ? message
            : throw new ApiErrorException("sms_draft_sent", 409);
    }

    // The draft as it would be sent now. Its version is part of the approval, so a change needs a new one.
    public async Task<SmsComposer.Letter> Open(
        SmsDbContext db,
        UserKey key,
        MessageEntry draft,
        CancellationToken ct
    )
    {
        var thread = await db.Conversations.SingleAsync(row => row.Id == draft.ConversationId, ct);
        return await composer.Open(
            db,
            key,
            await About(db, thread, ct),
            await Participant(db, draft.ParticipantId, ct),
            thread,
            key.OpenBody(draft.Id, draft.Body),
            draft.IncludeTitle,
            $"draft:{draft.Id:N}:{draft.Version}",
            ct
        );
    }

    // An answer in a conversation. The messages that went out before are part of the approval, so one approval sends one.
    public async Task<SmsComposer.Letter> Answer(
        SmsDbContext db,
        UserKey key,
        ConversationEntry thread,
        string text,
        CancellationToken ct
    )
    {
        if (thread.Kind != ConversationEntry.Guest)
        {
            throw new ApiErrorException("sms_own_conversation", 409);
        }
        var sent = await db.Dispatches.CountAsync(
            row =>
                db.Messages.Any(item =>
                    item.Id == row.Id
                    && item.ConversationId == thread.Id
                    && item.Leg == MessageEntry.Participant
                ),
            ct
        );
        return await composer.Open(
            db,
            key,
            await About(db, thread, ct),
            await Participant(db, thread.ParticipantId, ct),
            thread,
            text,
            false,
            $"thread:{thread.Id:N}:{sent}",
            ct
        );
    }

    // Null in a free conversation, which is about no item.
    private async Task<SmsItem?> About(SmsDbContext db, ConversationEntry thread, CancellationToken ct) =>
        thread.ItemKind == null
            ? null
            : await threads.About(db, thread, ct) ?? throw new ApiErrorException("sms_item_missing", 404);
}
