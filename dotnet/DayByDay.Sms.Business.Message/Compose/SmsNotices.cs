using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Tells the owner on their own phone that a participant answered. It is a message of its own, on another leg than the one
// that arrived, and carries a new code that only the owner's phone can use. The name and the words of the participant are
// in it only when the owner chose that.
internal sealed class SmsNotices(SmsStore store, SmsPolicy policy, SmsOutbox outbox, TimeProvider clock)
{
    private const string Prefix = "notice:";

    // The owner reads an answer in DayByDay in any case, so nothing is sent when they did not ask for it.
    public async Task Add(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry thread,
        SmsItem item,
        ParticipantEntry participant,
        string? question,
        Guid receipt,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        if (
            phone is not { Forwarding: true }
            || !policy.Allows(SmsPolicy.Notifications)
            || !policy.Covers(SmsPolicy.Notifications)
            || !await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Forwarding, ct)
        )
        {
            return;
        }
        var now = clock.GetUtcNow();
        var preview =
            phone.Previews && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Previews, ct);
        var answers =
            question != null
            && phone.Commands
            && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Commands, ct);
        var code = answers ? await outbox.Code(db, route, ct) : null;
        var message = outbox.Add(
            db,
            key,
            route,
            thread,
            new(
                $"{Prefix}{receipt:N}",
                MessageEntry.Notification,
                MessageEntry.Owner,
                key.OpenPhone(phone.Id, phone.Number),
                SmsPurposes.Forwarding,
                SmsPolicy.Notifications,
                now,
                SmsComposer.Useful(item, now)
            ),
            WordingRules.Notification(
                item,
                LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc,
                key.OpenName(participant.Id, participant.Name),
                question,
                question != null,
                preview,
                code,
                !await store.Introduced(db, route.Line, phone.Digest, ct)
            ),
            code == null ? null : (code, CodeEntry.Answer)
        );
        message.IncludeTitle = preview;
    }

    // The words of the notice that was ordered with this key, for a phone that shows or does something else now.
    public static async Task<string> Words(
        SmsDbContext db,
        UserKey key,
        string order,
        SmsItem item,
        TimeZoneInfo zone,
        bool preview,
        string? code,
        bool introduce,
        CancellationToken ct
    )
    {
        var receipt = Guid.ParseExact(order[Prefix.Length..], "N");
        var answer = await db.Messages.AsNoTracking().SingleAsync(row => row.ReceiptId == receipt, ct);
        var participant = await db
            .Participants.AsNoTracking()
            .SingleAsync(row => row.Id == answer.ParticipantId, ct);
        var asked = answer.Kind == MessageEntry.Ask;
        return WordingRules.Notification(
            item,
            zone,
            key.OpenName(participant.Id, participant.Name),
            asked ? ReplyRules.Read(key.OpenBody(answer.Id, answer.Body))?.Text : null,
            asked,
            preview,
            code,
            introduce
        );
    }
}
