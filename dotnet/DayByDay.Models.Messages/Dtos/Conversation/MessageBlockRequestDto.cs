namespace DayByDay.Models.Messages.Dtos.Conversation;

// Blocks a person, whose texts are not kept from then on, or ends that.
public sealed record MessageBlockRequestDto(bool Blocked);
