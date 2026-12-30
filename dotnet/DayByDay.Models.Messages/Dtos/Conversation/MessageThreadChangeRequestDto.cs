namespace DayByDay.Models.Messages.Dtos.Conversation;

// Read marks every message of the conversation as read here. Closed ends the conversation. A field that is left out stays
// as it is.
public sealed record MessageThreadChangeRequestDto(
    bool? Read = null,
    bool? Closed = null,
    bool? Reviewed = null
);
