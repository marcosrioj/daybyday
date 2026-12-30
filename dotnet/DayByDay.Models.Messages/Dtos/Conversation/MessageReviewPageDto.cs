namespace DayByDay.Models.Messages.Dtos.Conversation;

// Messages that could not be tied to one conversation with certainty. DayByDay did nothing with them.
public sealed record MessageReviewPageDto(MessageDto[] Items, bool HasMore, int Total);
