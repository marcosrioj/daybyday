namespace DayByDay.Models.Messages.Dtos.Conversation;

// A saved draft and the message it would send now, with the approval of exactly that. Preview is null for a caller that may not
// read this channel, because it can repeat what somebody else wrote. ParticipantId is the person whom a text goes to, for the
// next one to them, and null for an email.
public sealed record MessageDraftResultDto(
    Guid Id,
    Guid ThreadId,
    Guid? ParticipantId,
    int Version,
    MessagePreviewResultDto? Preview
);
