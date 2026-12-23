namespace DayByDay.Models.Planning.Dtos.Overview;

// What an assistant is told about itself with the context. CentralMemory is the user's answer about this assistant, or null
// while they have none. Rules are the user's own, from Settings. Question is there when the assistant should ask the user.
public sealed record TodayAssistantDto(bool? CentralMemory, string? Rules, string? Question);
