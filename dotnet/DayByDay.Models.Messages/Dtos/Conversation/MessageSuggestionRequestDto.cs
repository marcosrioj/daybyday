namespace DayByDay.Models.Messages.Dtos.Conversation;

// The answer to a suggested change. Version is the one that came with the change, so nothing happens to a record that the user
// did not see.
public sealed record MessageSuggestionRequestDto(bool Apply, string? Version = null);
