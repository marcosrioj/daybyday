namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageDraftPageDto(MessageDraftSummaryDto[] Items, bool HasMore, int Total);
