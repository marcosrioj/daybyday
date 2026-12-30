namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageThreadPageDto(MessageThreadSummaryDto[] Items, bool HasMore, int Total);
