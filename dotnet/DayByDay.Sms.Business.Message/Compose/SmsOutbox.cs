using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Adds a message, its code and the order to send it. The caller saves all of them in one transaction, so an order never
// exists without its message and a message is never sent without its order.
internal sealed class SmsOutbox(
    SmsStore store,
    SmsPolicy policy,
    ICurrentUser user,
    ILookupDigest digest,
    TimeProvider clock
)
{
    private const string Prefix = "approval:";
    private const int ApprovalLength = 32;

    // Who a message goes to, what allows it and what it is about.
    public sealed record Order(
        string Key,
        string Kind,
        string Leg,
        string Recipient,
        string Purpose,
        string Use,
        DateTimeOffset NotBeforeUtc,
        DateTimeOffset ExpiresUtc
    );

    // A code that this number never gave out for this user. Digests are compared, because codes are not kept.
    public async Task<string> Code(SmsDbContext db, SmsStore.Route route, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = CodeRules.Create();
            var found = store.Code(code);
            if (
                !await db.Codes.AnyAsync(
                    row => row.AssignmentId == route.Assignment.Id && row.Digest == found,
                    ct
                )
                && !db.Codes.Local.Any(row => row.AssignmentId == route.Assignment.Id && row.Digest == found)
            )
            {
                return code;
            }
        }
        throw new ApiErrorException("sms_code_unavailable", 503);
    }

    // Draft is the saved draft that becomes this message, or null for a new one.
    public MessageEntry Add(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry? thread,
        Order order,
        string text,
        (string Code, string Action)? code,
        MessageEntry? draft = null
    )
    {
        var now = clock.GetUtcNow();
        var message = draft;
        if (message == null)
        {
            var id = Guid.NewGuid();
            message = new()
            {
                Id = id,
                UserId = db.UserScope,
                ConversationId = thread?.Id,
                ParticipantId = order.Leg == MessageEntry.Participant ? thread?.ParticipantId : null,
                Direction = MessageEntry.Out,
                Leg = order.Leg,
                Kind = order.Kind,
                Body = "",
                State = SmsStates.Pending,
                Currency = "",
                Source = store.Source,
                Agent = user.Agent,
                Version = 1,
                CreatedUtc = now,
            };
            db.Messages.Add(message);
        }
        message.Kind = order.Kind;
        message.State = SmsStates.Pending;
        message.Reason = null;
        Write(message, key, text);
        var recipient = store.Digest(order.Recipient);
        db.Dispatches.Add(
            new()
            {
                Id = message.Id,
                UserId = db.UserScope,
                Key = order.Key,
                Purpose = order.Purpose,
                Use = order.Use,
                Provider = route.Line.Provider,
                AssignmentId = route.Assignment.Id,
                Recipient = key.SealRecipient(message.Id, order.Recipient),
                Destination = recipient,
                Facts = order.Use == SmsPolicy.Control ? "" : thread?.Facts ?? "",
                State = DispatchEntry.Queued,
                NotBeforeUtc = order.NotBeforeUtc,
                ExpiresUtc = order.ExpiresUtc,
                CreatedUtc = now,
            }
        );
        if (code is { } reference && thread != null)
        {
            var until = now + policy.CodeLife;
            db.Codes.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = db.UserScope,
                    AssignmentId = route.Assignment.Id,
                    Digest = store.Code(reference.Code),
                    Sender = recipient,
                    Role = order.Leg,
                    Action = reference.Action,
                    ConversationId = thread.Id,
                    MessageId = message.Id,
                    ItemVersion = thread.ItemVersion,
                    Facts = thread.Facts,
                    ExpiresUtc = until < thread.ExpiresUtc ? until : thread.ExpiresUtc,
                    CreatedUtc = now,
                }
            );
        }
        return message;
    }

    // Puts the words into a message. Its size and its cost follow them.
    public void Write(MessageEntry message, UserKey key, string text)
    {
        var size = SegmentRules.Measure(text);
        if (size.Segments > SmsLimits.MaxSegments)
        {
            throw ApiErrorException.Rejected(
                "invalid_sms",
                "text",
                $"The message needs more than {SmsLimits.MaxSegments} segments. Shorten it."
            );
        }
        var prices = policy.Prices;
        message.Body = key.SealBody(message.Id, text);
        message.Segments = size.Segments;
        message.Currency = prices.Currency;
        message.EstimateMicros = CostRules.Message(size.Segments, prices);
        message.UpdatedUtc = clock.GetUtcNow();
    }

    // Keeps what the user wrote without sending it. Reason says why it waits for a review, or is null for a plain draft.
    public MessageEntry Draft(
        SmsDbContext db,
        UserKey key,
        ConversationEntry thread,
        SmsComposer.Letter letter,
        string? reason
    )
    {
        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var message = new MessageEntry
        {
            Id = id,
            UserId = db.UserScope,
            ConversationId = thread.Id,
            ParticipantId = letter.Participant.Id,
            Direction = MessageEntry.Out,
            Leg = MessageEntry.Participant,
            Kind = letter.Kind,
            Body = key.SealBody(id, letter.Text),
            IncludeTitle = letter.IncludeTitle,
            State = SmsStates.Draft,
            Reason = reason,
            Currency = policy.Prices.Currency,
            Source = store.Source,
            Agent = user.Agent,
            NeedsReview = reason != null,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Messages.Add(message);
        thread.NeedsReview |= reason != null;
        thread.Version++;
        thread.UpdatedUtc = now;
        return message;
    }

    // Sends an approved letter to its participant. Key names it, so that one approval sends it once.
    public async Task<MessageEntry> Send(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry thread,
        SmsComposer.Letter letter,
        string orderKey,
        MessageEntry? draft,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var code = await Code(db, route, ct);
        var message = Add(
            db,
            key,
            route,
            thread,
            new(
                orderKey,
                letter.Kind,
                MessageEntry.Participant,
                letter.Number,
                SmsPurposes.Appointments,
                letter.Use,
                now,
                SmsComposer.Useful(letter.Item, now)
            ),
            SmsComposer.Render(letter, code),
            (code, CodeEntry.Invite),
            draft
        );
        // The question that waited for an answer has one now.
        thread.NeedsReview = false;
        thread.Version++;
        thread.UpdatedUtc = now;
        return message;
    }

    // Name the message that one approval sends: a draft, or these words in this conversation. The same approval with other
    // words names nothing that was sent, so it is refused instead of answered with the earlier message.
    public static string Approved(string? approval, Guid draft) => Approved(approval, draft.ToString("N"));

    public string Approved(string? approval, Guid thread, string text) =>
        Approved(approval, digest.Of($"{thread:N}\n{text}", "sms.approval")[..ApprovalLength]);

    private static string Approved(string? approval, string subject) =>
        $"{Prefix}{(approval is { Length: ApprovalLength } ? approval : "none")}:{subject}";

    // The message that this key already ordered, or null.
    public async Task<SmsSendResultDto?> Sent(
        SmsDbContext db,
        UserKey key,
        string orderKey,
        CancellationToken ct
    )
    {
        var found = await db
            .Dispatches.Where(row => row.Key == orderKey)
            .Join(db.Messages, row => row.Id, item => item.Id, (row, item) => new { row, item })
            .AsNoTracking()
            .SingleOrDefaultAsync(ct);
        if (found?.item.ConversationId is not { } thread)
        {
            return null;
        }
        var text = key.OpenBody(found.item.Id, found.item.Body);
        var size = SegmentRules.Measure(text);
        return new(
            found.item.Id,
            thread,
            found.item.State,
            new(
                (await SmsCodes.Hide(store, db, [text], CodeRules.Placeholder, ct))[0],
                PhoneRules.Mask(key.OpenRecipient(found.row.Id, found.row.Recipient)),
                size.Units,
                found.item.Segments,
                size.Encoding,
                found.item.Currency,
                found.item.EstimateMicros,
                orderKey.Substring(Prefix.Length, ApprovalLength),
                null
            )
        );
    }

    // The random name of one attempt, 32 lower-case hexadecimal characters.
    public static string Reference() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
