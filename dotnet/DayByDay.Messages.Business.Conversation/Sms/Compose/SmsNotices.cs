using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Compose;

// What the owner's own phone gets apart from reminders: what a participant wrote, as a message of its own on another leg
// than the one that arrived, and the answer to a text of the owner that did nothing, that could have meant several things or
// that OpenAI put into the planner. Names and words of other people are in it only when the owner chose that.
internal sealed class SmsNotices(
    SmsStore store,
    SmsPolicy policy,
    SmsOutbox outbox,
    SmsLedger ledger,
    ILookupDigest digest,
    TimeProvider clock
)
{
    private const string Prefix = "notice:";

    // A phone that answers by itself never keeps an exchange going for longer.
    private const int AnswersPerDay = 20;

    // The owner reads the message in DayByDay in any case, so nothing is sent when they did not ask for it.
    public async Task Add(
        MessagesDbContext db,
        Letter letter,
        SmsStore.Route route,
        ConversationEntry thread,
        ParticipantEntry participant,
        bool confirmed,
        CancellationToken ct
    )
    {
        var key = letter.Key;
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
        var titles = await Titles(db, route, phone, ct);
        var message = outbox.Add(
            db,
            key,
            route,
            thread,
            new(
                $"{Prefix}{letter.Receipt.Id:N}",
                MessageEntry.Notification,
                MessageEntry.Owner,
                key.OpenPhone(phone.Id, phone.Number),
                SmsPurposes.Forwarding,
                SmsPolicy.Notifications,
                now,
                now.AddDays(1)
            ),
            WordingRules.Notification(
                When(thread, phone),
                Name(key, participant),
                letter.Text,
                confirmed,
                titles,
                await Commands(db, route, phone, ct),
                !await store.Introduced(db, route.Line, phone.Digest, ct)
            )
        );
        message.IncludeTitle = titles;
    }

    // The words of the notice that was ordered with this key, for a phone that shows or does something else now.
    public static async Task<string> Words(
        MessagesDbContext db,
        UserKey key,
        string order,
        ConversationEntry thread,
        PhoneEntry phone,
        bool preview,
        bool answers,
        bool introduce,
        CancellationToken ct
    )
    {
        var receipt = Guid.ParseExact(order[Prefix.Length..], "N");
        var answer = await db.Messages.AsNoTracking().SingleAsync(row => row.ReceiptId == receipt, ct);
        var participant = await db
            .Participants.AsNoTracking()
            .SingleAsync(row => row.Id == answer.ParticipantId, ct);
        return WordingRules.Notification(
            When(thread, phone),
            Name(key, participant),
            key.OpenBody(answer.Id, answer.Body),
            answer.Kind == MessageEntry.Confirm,
            preview,
            answers,
            introduce
        );
    }

    // Whether a reply of the owner does something now.
    public async Task<bool> Commands(
        MessagesDbContext db,
        SmsStore.Route route,
        PhoneEntry phone,
        CancellationToken ct
    ) => phone.Commands && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Commands, ct);

    // Whether titles, names and the words of other people may be on the owner's phone.
    public async Task<bool> Titles(
        MessagesDbContext db,
        SmsStore.Route route,
        PhoneEntry phone,
        CancellationToken ct
    ) => phone.Previews && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Previews, ct);

    // Answers a text of the owner, at once and also at night, because they are writing now. They agreed to that with the
    // replies that do something, and nothing answers while an installation has not turned such replies on. Words gets
    // whether the phone still has to learn how to stop, and whether titles and names may be in it.
    public async Task Answer(
        MessagesDbContext db,
        UserKey key,
        Guid receipt,
        SmsStore.Route? route,
        PhoneEntry phone,
        ConversationEntry? thread,
        Func<bool, bool, string> words,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        if (
            route == null
            || !(policy.ActionsOn || policy.RepliesOn)
            || !await Commands(db, route, phone, ct)
            || !await ledger.Take(
                "answer",
                MessageDigests.Subject(digest, phone.Digest),
                SmsLedger.Day,
                AnswersPerDay,
                now,
                ct
            )
        )
        {
            return;
        }
        var titles = await Titles(db, route, phone, ct);
        var message = outbox.Add(
            db,
            key,
            route,
            thread,
            new(
                $"answer:{receipt:N}",
                MessageEntry.Result,
                MessageEntry.Owner,
                key.OpenPhone(phone.Id, phone.Number),
                SmsPolicy.Control,
                SmsPolicy.Control,
                now,
                now.AddHours(1)
            ),
            words(!await store.Introduced(db, route.Line, phone.Digest, ct), titles)
        );
        message.IncludeTitle = titles;
    }

    public static string When(ConversationEntry thread, PhoneEntry phone) =>
        WordingRules.When(
            thread.StartUtc,
            thread.ItemDate,
            LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc,
            WordingRules.English
        );

    public static string Name(UserKey key, ParticipantEntry row) =>
        WordingRules.Person(key.OpenName(row.Id, row.Name), key.OpenAddress(row.Id, row.Address));
}
