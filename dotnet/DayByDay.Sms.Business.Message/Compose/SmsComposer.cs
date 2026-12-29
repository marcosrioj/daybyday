using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.Compose;

// Builds the final text of a message to a participant and says whether it could go now. A preview, a draft and the message
// that is sent all come from here, so what a person approves is what goes out.
internal sealed class SmsComposer(SmsStore store, SmsPolicy policy, ILookupDigest digest, TimeProvider clock)
{
    // Everything that one message to a participant is made of. Once names the draft or the point in the conversation that
    // the message is for, so that one approval sends one message.
    public sealed record Letter(
        SmsItem Item,
        ParticipantEntry Participant,
        string Name,
        string Number,
        string Text,
        bool IncludeTitle,
        ConversationEntry? Thread,
        PhoneEntry? Phone,
        SmsStore.Route? Route,
        string Sender,
        TimeZoneInfo Zone,
        bool Introduced,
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
        var clean = SegmentRules.Clean(text);
        return clean.Length > SmsLimits.MaxText
                ? throw ApiErrorException.Rejected(
                    "invalid_sms",
                    "text",
                    $"Use at most {SmsLimits.MaxText} characters."
                )
            : required && clean.Length == 0
                ? throw ApiErrorException.Rejected("invalid_sms", "text", "Write the message.")
            : clean;
    }

    public async Task<Letter> Open(
        SmsDbContext db,
        UserKey key,
        SmsItem item,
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
        var number = key.OpenNumber(participant.Id, participant.Number);
        var sender = phone == null ? "" : key.OpenSender(phone.Id, phone.SenderName);
        var zone = LocalTime.Find(phone?.Zone) ?? TimeZoneInfo.Utc;
        return new(
            item,
            participant,
            key.OpenName(participant.Id, participant.Name),
            number,
            text,
            includeTitle,
            thread,
            phone,
            route,
            sender,
            zone,
            route != null && await store.Introduced(db, route.Line, participant.Digest, ct),
            once,
            await Problem(db, item, participant, thread, phone, route, sender, number, ct)
        );
    }

    public static string Render(Letter letter, string code) =>
        letter.Invites
            ? WordingRules.Invitation(
                letter.Item,
                letter.Zone,
                letter.Sender,
                letter.Text,
                code,
                letter.IncludeTitle,
                letter.Participant.Language
            )
            : WordingRules.Message(
                letter.Sender,
                letter.Text,
                code,
                letter.Thread?.ConfirmedUtc != null,
                !letter.Introduced,
                letter.Participant.Language
            );

    public SmsPreviewResultDto Preview(Letter letter)
    {
        var text = Render(letter, CodeRules.Placeholder);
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
            letter.Problem ?? (size.Segments > SmsLimits.MaxSegments ? "too_long" : null)
        );
    }

    // Names this text for this item and this phone. It is no secret and grants nothing: it only ties the approval of a
    // person to what they saw.
    private string Approval(Letter letter, string text) =>
        digest.Of(
            string.Join(
                '\n',
                store.UserId.ToString("N"),
                letter.Item.About,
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
        SmsDbContext db,
        SmsItem item,
        ParticipantEntry participant,
        ConversationEntry? thread,
        PhoneEntry? phone,
        SmsStore.Route? route,
        string sender,
        string number,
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
        if (sender.Length == 0)
        {
            return "no_sender";
        }
        if (item.Series)
        {
            return "choose_occurrence";
        }
        if (thread is { State: ConversationEntry.Closed } || thread?.ExpiresUtc <= now || Over(item, now))
        {
            return "closed";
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
        if (!await store.Consented(db, route.Line, participant.Digest, SmsPurposes.Appointments, ct))
        {
            return "no_consent";
        }
        var use = thread?.IntroducedUtc == null ? SmsPolicy.Appointments : SmsPolicy.Replies;
        return policy.Allows(use) && policy.Covers(use) ? null : "not_enabled";
    }

    // How long a message about an item is worth sending: until it is over, and at most a day.
    public static DateTimeOffset Useful(SmsItem item, DateTimeOffset now)
    {
        var day = now.AddDays(1);
        return (item.EndUtc ?? item.StartUtc) is { } end && end < day ? end : day;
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
            string.IsNullOrEmpty(approval) ? "sms_approval_required" : "sms_approval_changed",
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
        new("sms_blocked", 409) { Details = new Dictionary<string, object?> { ["reason"] = reason } };

    // An appointment in the past is not confirmed or asked about any more.
    private static bool Over(SmsItem item, DateTimeOffset now) =>
        item.Completed
        || (item.EndUtc ?? item.StartUtc) is { } end && end < now
        || item.Date is { } date
            && item.StartUtc == null
            && date.AddDays(2) < DateOnly.FromDateTime(now.UtcDateTime);
}
