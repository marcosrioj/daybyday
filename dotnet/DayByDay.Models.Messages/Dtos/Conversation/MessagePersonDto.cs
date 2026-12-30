namespace DayByDay.Models.Messages.Dtos.Conversation;

// Somebody in a conversation. Name is what stands for them: the name, or the number or address of somebody without one.
// Address is the email address, or the number with most of its digits hidden. Nothing that a blocked person writes is kept.
public sealed record MessagePersonDto(Guid Id, string Channel, string Name, string Address, bool Blocked);
