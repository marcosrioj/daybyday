using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Receive;

// What every kind of reply shares: opening the message that waits, finding the one conversation it certainly belongs to,
// and keeping it encrypted with the key of the user. The caller holds the lock of the user and saves.
internal sealed class SmsReceipts(
    SmsStore store,
    SmsItems items,
    SmsPolicy policy,
    SmsLedger ledger,
    IFileVault vault,
    ILookupDigest digest,
    TimeProvider clock
)
{
    // After this many wrong codes in an hour no code of that phone is looked at.
    private const int WrongCodesPerHour = 10;
    private const string WrongCode = "wrong_code";
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    public sealed record Letter(ReceiptEntry Receipt, SmsPayload Payload, UserKey Key)
    {
        public ReplyRules.Command? Command => ReplyRules.Read(Payload.Text);
    }

    // The code, the conversation, the item and the number that a message certainly belongs to.
    public sealed record Match(CodeEntry Code, ConversationEntry Thread, SmsItem Item, SmsStore.Route Route);

    // Null when another worker finished it.
    public async Task<Letter?> Open(SmsDbContext db, Guid id, CancellationToken ct)
    {
        var receipt = await db.Receipts.SingleOrDefaultAsync(
            row => row.Id == id && row.State == ReceiptEntry.Waiting,
            ct
        );
        return receipt == null
            ? null
            : new(receipt, SmsPayload.Open(vault, receipt.Id, receipt.Payload!), await store.Key(ct));
    }

    // Exactly one conversation, or the reason why there is none. Every condition of a code is checked here: the number and
    // its present user, the phone that wrote, the role, the kind of answer, the time, the conversation and what the item
    // says now. The code alone never decides.
    public async Task<(Match? Match, string? Problem)> Find(
        SmsDbContext db,
        Letter letter,
        string role,
        string action,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var receipt = letter.Receipt;
        var subject = SmsDigests.Subject(digest, receipt.Sender);
        if (await SmsLedger.Count(db, WrongCode, subject, Hour, now, ct) >= WrongCodesPerHour)
        {
            return (null, "too_many_codes");
        }
        var found = store.Code(letter.Command!.Code);
        var code = await db.Codes.SingleOrDefaultAsync(
            row => row.AssignmentId == receipt.AssignmentId && row.Digest == found,
            ct
        );
        if (
            code == null
            || code.Sender != receipt.Sender
            || code.Role != role
            || code.Action != action
            || code.RevokedUtc != null
        )
        {
            await ledger.Take(WrongCode, subject, Hour, WrongCodesPerHour, now, ct);
            return (null, WrongCode);
        }
        if (code.UsedUtc != null)
        {
            return (null, "used_code");
        }
        if (code.ExpiresUtc <= now)
        {
            return (null, "expired_code");
        }
        var route = await store.Current(db, ct);
        if (
            route == null
            || route.Assignment.Id != code.AssignmentId
            || route.Assignment.SuspendedUtc != null
            || route.Line.Status != LineEntry.Active
        )
        {
            return (null, "number_changed");
        }
        var thread = await db.Conversations.SingleAsync(row => row.Id == code.ConversationId, ct);
        if (thread.State != ConversationEntry.Open || thread.ExpiresUtc <= now)
        {
            return (null, "closed");
        }
        var item = await items.Find(thread.ItemKind, thread.ItemId, ct);
        return item == null ? (null, "item_removed")
            : items.Facts(item) != code.Facts ? (null, "item_changed")
            : (new(code, thread, item, route), null);
    }

    // Why a reply of the owner does nothing, or null: it needs their connected phone and their consent to commands.
    public async Task<string?> OwnerProblem(SmsDbContext db, Letter letter, Match match, CancellationToken ct)
    {
        var phone = await store.Phone(db, ct);
        return phone == null || phone.Digest != letter.Receipt.Sender ? "phone_changed"
            : !phone.Commands
            || !await store.Consented(db, match.Route.Line, phone.Digest, SmsPurposes.Commands, ct)
                ? "commands_off"
            : null;
    }

    // The participant of the conversation, when the message is from them and they still agree to messages.
    public async Task<(ParticipantEntry? Participant, string? Problem)> Guest(
        SmsDbContext db,
        Letter letter,
        Match match,
        CancellationToken ct
    )
    {
        var participant = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == match.Thread.ParticipantId && row.RemovedUtc == null,
            ct
        );
        return participant == null || participant.Digest != letter.Receipt.Sender ? (null, "phone_changed")
            : !policy.ParticipantsOn ? (null, "not_enabled")
            : !await store.Consented(db, match.Route.Line, participant.Digest, SmsPurposes.Appointments, ct)
                ? (null, "no_consent")
            : (participant, null);
    }

    // Uses the code up. False when it was used or revoked in the meantime.
    public async Task<bool> Use(SmsDbContext db, Letter letter, Match match, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db
                .Codes.Where(row => row.Id == match.Code.Id && row.UsedUtc == null && row.RevokedUtc == null)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.UsedUtc, now)
                            .SetProperty(row => row.UsedBy, letter.Receipt.Id),
                    ct
                ) == 1;
    }

    // Keeps the message with the key of the user and finishes the receipt, whose own copy of the text ends here.
    public MessageEntry Keep(
        SmsDbContext db,
        Letter letter,
        string kind,
        string leg,
        ConversationEntry? thread,
        Guid? participant,
        string? review = null
    )
    {
        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var prices = policy.Prices;
        var message = new MessageEntry
        {
            Id = id,
            UserId = db.UserScope,
            ConversationId = thread?.Id,
            ParticipantId = participant,
            ReceiptId = letter.Receipt.Id,
            Direction = MessageEntry.In,
            Leg = leg,
            Kind = kind,
            Body = letter.Key.SealBody(id, letter.Payload.Text),
            State = SmsStates.Received,
            Reason = review,
            Segments = letter.Receipt.Segments,
            Currency = prices.Currency,
            EstimateMicros = letter.Receipt.Segments * prices.Inbound,
            Source = store.Source,
            NeedsReview = review != null,
            Version = 1,
            CreatedUtc = letter.Receipt.CreatedUtc,
            UpdatedUtc = now,
        };
        db.Messages.Add(message);
        if (thread != null)
        {
            thread.UpdatedUtc = now;
            thread.Version++;
        }
        letter.Receipt.State = ReceiptEntry.Done;
        letter.Receipt.Outcome = review ?? kind;
        letter.Receipt.Payload = null;
        letter.Receipt.NextAttemptUtc = null;
        letter.Receipt.FinishedUtc = now;
        return message;
    }

    // Nothing is done and nothing is passed on. The owner reads the message in the review list, without a conversation,
    // because which one it belongs to would be a guess.
    public async Task Review(SmsDbContext db, Letter letter, string reason, CancellationToken ct)
    {
        var phone = await store.Phone(db, ct);
        var owner = phone?.Digest == letter.Receipt.Sender;
        var participant = owner
            ? null
            : await db
                .Participants.Where(row => row.Digest == letter.Receipt.Sender && row.RemovedUtc == null)
                .Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(ct);
        Keep(
            db,
            letter,
            MessageEntry.Unmatched,
            owner ? MessageEntry.Owner : MessageEntry.Participant,
            null,
            participant,
            reason
        );
    }
}
