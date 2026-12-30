using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsPreview;

// Shows a message before anything is saved or sent, with the same words and the same estimate.
internal sealed class GetSmsPreviewQueryHandler(
    SmsStore store,
    SmsPolicy policy,
    PlannerItems items,
    MessageThreads threads,
    SmsComposer composer,
    SmsDrafts drafts,
    TimeProvider clock
) : IRequestHandler<GetSmsPreviewQuery, SmsPreviewResultDto>
{
    public async Task<SmsPreviewResultDto> Handle(GetSmsPreviewQuery query, CancellationToken ct)
    {
        var request = query.Request;
        var text = SmsComposer.CheckText(request.Text, required: false);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        if (request.ThreadId is { } id)
        {
            var thread = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
                ?? throw new ApiErrorException("message_thread_missing", 404);
            return composer.Preview(await drafts.Answer(db, key, thread, text, ct));
        }
        var item = request.ItemId == null ? null : await items.Get(request.ItemKind, request.ItemId, ct);
        if (request.ParticipantId == null)
        {
            return await Reminder(db, key, item ?? Sample(), ct);
        }
        if (item == null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "itemId",
                "Name the task or event of the message."
            );
        }
        var participant = await SmsDrafts.Participant(db, request.ParticipantId, ct);
        var route = await store.Current(db, ct);
        var letter = await composer.Open(
            db,
            key,
            item,
            participant,
            route == null ? null : await threads.Current(db, route, item, participant.Id, ct),
            text,
            request.IncludeTitle,
            "",
            ct
        );
        // Only a saved draft has an approval, because that is what is sent.
        return composer.Preview(letter) with { Approval = "" };
    }

    // The user's own reminder. Nobody approves it, because the user chose it in the settings and on the item.
    private async Task<SmsPreviewResultDto> Reminder(
        MessagesDbContext db,
        UserKey key,
        PlannerItem item,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        var route = await store.Current(db, ct);
        var text = WordingRules.Reminder(
            item,
            LocalTime.Find(phone?.Zone) ?? TimeZoneInfo.Utc,
            phone?.Previews ?? false,
            item.Simple,
            phone?.Commands ?? false,
            phone == null || route == null || !await store.Introduced(db, route.Line, phone.Digest, ct)
        );
        var size = SegmentRules.Measure(text);
        var prices = policy.Prices;
        return new(
            text,
            phone == null ? "" : PhoneRules.Mask(key.OpenPhone(phone.Id, phone.Number)),
            size.Units,
            size.Segments,
            size.Encoding,
            prices.Currency,
            CostRules.Message(size.Segments, prices),
            "",
            phone == null ? "no_phone"
                : route == null ? "no_number"
                : !phone.Reminders ? "reminders_off"
                : null
        );
    }

    // Stands for a task of tomorrow when the user looks at their settings.
    private PlannerItem Sample() =>
        new(
            ConversationEntry.Task,
            "sample",
            "Water the plants",
            null,
            null,
            DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1),
            [],
            "sample",
            false,
            false,
            false,
            false,
            false,
            null
        );
}
