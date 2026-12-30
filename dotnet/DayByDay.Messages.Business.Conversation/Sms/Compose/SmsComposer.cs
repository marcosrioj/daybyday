using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Sms.Compose;

// Builds the final text of a message to a participant and says whether it could go now. A preview, a draft and the message
// that is sent all come from here, so what a person approves is what goes out.
internal sealed class SmsComposer(SmsStore store, SmsPolicy policy, ILookupDigest digest, TimeProvider clock)
{
    // Everything that one message to a participant is made of. Item is null in a free conversation, also when the user linked
    // some to it. Permission says what allows the message. Own says that it holds the words of the user and speaks of no
    // appointment, because the person did not agree to messages about one. Once names the draft or the point in the
    // conversation that the message is for, so that one approval sends one message.
    public sealed record Letter(
        PlannerItem? Item,
        ParticipantEntry Participant,
        string Number,
        string Text,
        bool IncludeTitle,
        ConversationEntry? Thread,
        PhoneEntry? Phone,
        SmsStore.Route? Route,
        string Sender,
        TimeZoneInfo Zone,
        bool Introduced,
        Permission Permission,
        bool Own,
        string Once,
        string? Problem
    )
    {
        // The first message of a conversation invites. A later one continues it.
        public bool Invites => Thread?.IntroducedUtc == null;
        public string Kind => Invites ? MessageEntry.Invitation : MessageEntry.Text;

        // Continuing a conversation is a reply, which has a switch of its own.
        public string Use => Invites ? SmsPolicy.Appointments : SmsPolicy.Replies;
    }

    public static string CheckText(string? text, bool required)
    {
        var clean = TextRules.Clean(text);
        return clean.Length > SmsLimits.MaxText
                ? throw ApiErrorException.Rejected(
                    "invalid_message",
                    "text",
                    $"Use at most {SmsLimits.MaxText} characters."
                )
            : required && clean.Length == 0
                ? throw ApiErrorException.Rejected("invalid_message", "text", "Write the message.")
            : clean;
    }

    public async Task<Letter> Open(
        MessagesDbContext db,
        UserKey key,
        PlannerItem? item,
        ParticipantEntry participant,
        ConversationEntry? thread,
        string text,
        bool includeTitle,
        string once,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        var route = await store.Current(db, ct);
        var number = key.OpenAddress(participant.Id, participant.Address);
        var sender = phone == null ? "" : key.OpenSender(phone.Id, phone.SenderName);
        var zone = LocalTime.Find(phone?.Zone) ?? TimeZoneInfo.Utc;
        var permission =
            route == null
                ? Permission.Missing
                : ConsentRules.Within(
                    await store.Permission(db, route.Line, participant.Digest, ct),
                    thread is { ItemKind: null }
                );
        return new(
            item,
            participant,
            number,
            text,
            includeTitle,
            thread,
            phone,
            route,
            sender,
            zone,
            route != null && await store.Introduced(db, route.Line, participant.Digest, ct),
            permission,
            // The user reads these words before they take the responsibility for them.
            permission == Permission.Responsibility
                || (permission != Permission.Consent && policy.ResponsibilityOn),
            once,
            await Problem(db, item, participant, thread, phone, route, sender, number, permission, ct)
        );
    }

    public static string Render(Letter letter) =>
        letter is { Invites: true, Own: false, Item: { } item }
            ? WordingRules.Invitation(
                item,
                letter.Zone,
                letter.Sender,
                letter.Text,
                letter.IncludeTitle,
                !letter.Introduced,
                letter.Participant.Language
            )
            : WordingRules.Message(
                letter.Sender,
                letter.Text,
                letter.Invites && letter.IncludeTitle ? letter.Item?.Title : null,
                !letter.Introduced,
                letter.Participant.Language
            );

    public SmsPreviewResultDto Preview(Letter letter)
    {
        var text = Render(letter);
        var size = SegmentRules.Measure(text);
        var prices = policy.Prices;
        return new(
            text,
            PhoneRules.Mask(letter.Number),
            size.Units,
            size.Segments,
            size.Encoding,
            prices.Currency,
            CostRules.Message(size.Segments, prices),
            Approval(letter, text),
            letter.Problem
                ?? (
                    size.Segments > SmsLimits.MaxSegments ? "too_long"
                    // There is no appointment that the message could be about without words of the user.
                    : letter.Own && letter.Text.Length == 0 ? "no_text"
                    : null
                )
        );
    }

    // Names this text for this item and this phone. It is no secret and grants nothing: it only ties the approval of a
    // person to what they saw.
    private string Approval(Letter letter, string text) =>
        digest.Of(
            string.Join(
                '\n',
                store.UserId.ToString("N"),
                letter.Item?.About ?? "",
                letter.Participant.Id.ToString("N"),
                letter.Participant.Digest,
                letter.Route?.Line.Phone ?? "",
                letter.Route?.Line.Generation.ToString(CultureInfo.InvariantCulture) ?? "",
                letter.Once,
                text
            ),
            "sms.approval"
        )[..32];

    // The first reason why nothing can be sent to this person now, or null.
    private async Task<string?> Problem(
        MessagesDbContext db,
        PlannerItem? item,
        ParticipantEntry participant,
        ConversationEntry? thread,
        PhoneEntry? phone,
        SmsStore.Route? route,
        string sender,
        string number,
        Permission permission,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        if (policy.Provider == null)
        {
            return "disabled";
        }
        if (route == null)
        {
            return "no_number";
        }
        if (phone == null)
        {
            return "no_phone";
        }
        if (!SenderRules.IsFull(sender))
        {
            return "no_sender";
        }
        if (participant.BlockedUtc != null)
        {
            return "person_blocked";
        }
        if (item is { Series: true })
        {
            return "choose_occurrence";
        }
        // A conversation that began goes on for as long as it is open, also after the appointment or the task.
        if (
            thread is { State: ConversationEntry.Closed }
            || thread?.ExpiresUtc <= now
            || (thread?.IntroducedUtc == null && item != null && Over(item, now))
        )
        {
            return "closed";
        }
        if (!PhoneRules.IsPhone(number))
        {
            return "sends_only";
        }
        // A fictional number exists in simulation only, and a real one never enters it.
        if (
            PhoneRules.IsFictional(number) != policy.Simulated
            || !policy.CoversCountry(PhoneRules.Country(number, DateOnly.FromDateTime(now.UtcDateTime)))
        )
        {
            return "country";
        }
        if (await store.Suppressed(db, route.Line, participant.Digest, ct))
        {
            return "opted_out";
        }
        if (!ConsentRules.Allows(permission))
        {
            return permission == Permission.Declined ? "declined" : "no_consent";
        }
        var use = thread?.IntroducedUtc == null ? SmsPolicy.Appointments : SmsPolicy.Replies;
        if (!policy.Allows(use) || !policy.Covers(use))
        {
            return "not_enabled";
        }
        if (permission == Permission.Consent)
        {
            return null;
        }
        return permission == Permission.Responsibility && !policy.ResponsibilityOn ? "not_enabled"
            // Someone who never agreed is not written to again and again.
            : await store.Unanswered(db, participant.Digest, ct) >= SmsLimits.MaxUnanswered ? "unanswered"
            : null;
    }

    // How long a letter is worth sending: at most a day, and an invitation only until the appointment is over.
    public static DateTimeOffset Useful(Letter letter, DateTimeOffset now)
    {
        var day = now.AddDays(1);
        return letter.Invites && (letter.Item?.EndUtc ?? letter.Item?.StartUtc) is { } end && end < day
            ? end
            : day;
    }

    // A letter goes out only as the person approved it, and only when nothing keeps it back. Without the approval, or with
    // one of something else, the details say what would be sent, so that the person can decide.
    public static void Check(SmsPreviewResultDto preview, string? approval)
    {
        if (preview.Problem is { } reason)
        {
            throw Blocked(reason);
        }
        if (approval == preview.Approval)
        {
            return;
        }
        throw new ApiErrorException(
            string.IsNullOrEmpty(approval) ? "message_approval_required" : "message_approval_changed",
            409
        )
        {
            Details = new Dictionary<string, object?>
            {
                ["text"] = preview.Text,
                ["recipient"] = preview.MaskedRecipient,
                ["segments"] = preview.Segments,
                ["currency"] = preview.Currency,
                ["estimateMicros"] = preview.EstimateMicros,
                ["approval"] = preview.Approval,
            },
        };
    }

    public static ApiErrorException Blocked(string reason) =>
        new("message_blocked", 409) { Details = new Dictionary<string, object?> { ["reason"] = reason } };

    // Nobody is invited to an appointment in the past.
    private static bool Over(PlannerItem item, DateTimeOffset now) =>
        item.Completed
        || (item.EndUtc ?? item.StartUtc) is { } end && end < now
        || item.Date is { } date
            && item.StartUtc == null
            && date < DateOnly.FromDateTime(now.UtcDateTime).AddDays(-2);
}
