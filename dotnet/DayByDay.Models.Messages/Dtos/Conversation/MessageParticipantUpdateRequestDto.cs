namespace DayByDay.Models.Messages.Dtos.Conversation;

// Leave Number out to keep it. Another number needs a consent of its own.
public sealed record MessageParticipantUpdateRequestDto(
    int Version,
    string? Name,
    string Language,
    string? Number = null
);
