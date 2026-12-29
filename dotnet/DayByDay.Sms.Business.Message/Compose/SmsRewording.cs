using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// The words that the messages waiting for the owner's own phone have after the owner changed a choice, so that nothing goes
// out that they no longer want on it. Each stays the same message about the same thing, with its code as long as that works.
internal sealed class SmsRewording(SmsStore store, SmsItems items)
{
    public sealed record Words(MessageEntry Message, string Text, bool IncludeTitle);

    // Only the messages that need other words. The caller saved the choices and saves the messages.
    public async Task<List<Words>> Find(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        PhoneEntry phone,
        CancellationToken ct
    )
    {
        var waiting = await db
            .Dispatches.Where(row =>
                (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                && row.Destination == phone.Digest
            )
            .Join(
                db.Messages.Where(row =>
                    row.Kind == MessageEntry.Reminder || row.Kind == MessageEntry.Notification
                ),
                order => order.Id,
                message => message.Id,
                (order, message) => new { order.Key, message }
            )
            .ToArrayAsync(ct);
        var changed = new List<Words>();
        if (waiting.Length == 0)
        {
            return changed;
        }
        var zone = LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc;
        var titles =
            phone.Previews && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Previews, ct);
        var introduce = !await store.Introduced(db, route.Line, phone.Digest, ct);
        foreach (var order in waiting)
        {
            var message = order.message;
            var thread = await db.Conversations.SingleAsync(row => row.Id == message.ConversationId, ct);
            if (await items.Find(thread.ItemKind, thread.ItemId, ct) is not { } item)
            {
                // The last look before the send ends it.
                continue;
            }
            var text = key.OpenBody(message.Id, message.Body);
            var code = await Code(db, message, text, ct);
            var words =
                message.Kind == MessageEntry.Reminder
                    ? WordingRules.Reminder(
                        item,
                        zone,
                        code ?? "",
                        titles,
                        item.Simple,
                        code != null,
                        introduce
                    )
                    : await SmsNotices.Words(db, key, order.Key, item, zone, titles, code, introduce, ct);
            if (words != text)
            {
                changed.Add(new(message, words, titles));
            }
        }
        return changed;
    }

    // The code in this message while it works, or null. Only its digest is kept, so the text has it.
    private async Task<string?> Code(SmsDbContext db, MessageEntry message, string text, CancellationToken ct)
    {
        var digest = await db
            .Codes.Where(row => row.MessageId == message.Id && row.UsedUtc == null && row.RevokedUtc == null)
            .Select(row => row.Digest)
            .SingleOrDefaultAsync(ct);
        return digest == null ? null : CodeRules.Find(text).LastOrDefault(word => store.Code(word) == digest);
    }
}
