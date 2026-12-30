using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Compose;

// Adds a message and the order to send it. The caller saves both in one transaction, so an order never exists without its
// message and a message is never sent without its order.
internal sealed class SmsOutbox(
    SmsStore store,
    SmsPolicy policy,
    PlannerItems items,
    ICurrentUser user,
    ILookupDigest digest,
    TimeProvider clock
)
{
    private const string Prefix = "approval:";
    private const int ApprovalLength = 32;

    // Who a message goes to, what allows it and what it is about. Facts is null for what the conversation began with.
    public sealed record Order(
        string Key,
        string Kind,
        string Leg,
        string Recipient,
        string Purpose,
        string Use,
        DateTimeOffset NotBeforeUtc,
        DateTimeOffset ExpiresUtc,
        string? Facts = null
    );

    // Draft is the saved draft that becomes this message, or null for a new one.
    public MessageEntry Add(
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry? thread,
        Order order,
        string text,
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
                Channel = MessageChannels.Sms,
                ConversationId = thread?.Id,
                ParticipantId = order.Leg == MessageEntry.Participant ? thread?.ParticipantId : null,
                Direction = MessageEntry.Out,
                Leg = order.Leg,
                Kind = order.Kind,
                Body = "",
                State = MessageStates.Pending,
                Currency = "",
                Source = store.Source,
                Agent = user.Agent,
                Version = 1,
                CreatedUtc = now,
            };
            db.Messages.Add(message);
        }
        if (thread != null)
        {
            thread.LastUtc = now;
        }
        message.Kind = order.Kind;
        message.State = MessageStates.Pending;
        message.Reason = null;
        Write(message, key, text);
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
                Destination = store.Digest(order.Recipient),
                Facts = order.Use == SmsPolicy.Control ? "" : order.Facts ?? thread?.Facts ?? "",
                State = DispatchEntry.Queued,
                NotBeforeUtc = order.NotBeforeUtc,
                ExpiresUtc = order.ExpiresUtc,
                CreatedUtc = now,
            }
        );
        return message;
    }

    // Puts the words into a message. Its size and its cost follow them.
    public void Write(MessageEntry message, UserKey key, string text)
    {
        var size = SegmentRules.Measure(text);
        if (size.Segments > SmsLimits.MaxSegments)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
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
        MessagesDbContext db,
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
            Channel = MessageChannels.Sms,
            ConversationId = thread.Id,
            ParticipantId = letter.Participant.Id,
            Direction = MessageEntry.Out,
            Leg = MessageEntry.Participant,
            Kind = letter.Kind,
            Body = key.SealBody(id, letter.Text),
            IncludeTitle = letter.IncludeTitle,
            State = MessageStates.Draft,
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
        thread.LastUtc = now;
        thread.UpdatedUtc = now;
        return message;
    }

    // Sends an approved letter to its participant. Key names it, so that one approval sends it once.
    public MessageEntry Send(
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry thread,
        SmsComposer.Letter letter,
        string orderKey,
        MessageEntry? draft = null
    )
    {
        var now = clock.GetUtcNow();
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
                SmsComposer.Useful(letter, now),
                letter.Item == null ? null : items.Facts(letter.Item)
            ),
            SmsComposer.Render(letter),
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
    public async Task<MessageSendResultDto?> Sent(
        MessagesDbContext db,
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
        var preview = new SmsPreviewResultDto(
            text,
            PhoneRules.Mask(key.OpenRecipient(found.row.Id, found.row.Recipient)),
            size.Units,
            found.item.Segments,
            size.Encoding,
            found.item.Currency,
            found.item.EstimateMicros,
            orderKey.Substring(Prefix.Length, ApprovalLength),
            null
        );
        return new(
            found.item.Id,
            thread,
            found.item.State,
            found.item.Reason,
            new(MessageChannels.Sms, preview, null)
        );
    }

    // The random name of one attempt, 32 lower-case hexadecimal characters.
    public static string Reference() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
