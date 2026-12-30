namespace DayByDay.Models.Messages.Dtos.Conversation;

// One message. Direction is in or out, and Leg is owner or participant: the phone on the other end. Participant is the name
// of the person that the message is from, to or about, also when it belongs to no conversation. A question that is forwarded
// to the owner is a message of its own on another leg. Effect is what OpenAI did in the planner because of it, or null, and
// Outcomes what each step came to. Origin names the message as the source of a task or event. ParentId is the message that this one answers or forwards. Email is set for an email.
// Amounts are millionths of Currency. Price is what the provider billed, once it says so.
public sealed record MessageDto(
    Guid Id,
    Guid? ThreadId,
    string Channel,
    Guid? ParentId,
    string Direction,
    string Leg,
    string? Participant,
    string Kind,
    string Text,
    string State,
    string? Reason,
    int Segments,
    string Currency,
    long EstimateMicros,
    long? PriceMicros,
    string Source,
    string? Agent,
    bool NeedsReview,
    MessageEffectDto? Effect,
    MessageOutcomeDto[] Outcomes,
    MessageEmailDto? Email,
    MessageOriginDto? Origin,
    int Version,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? AcceptedUtc,
    DateTimeOffset? DeliveredUtc
);
