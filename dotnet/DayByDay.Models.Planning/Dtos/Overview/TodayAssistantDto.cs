namespace DayByDay.Models.Planning.Dtos.Overview;

// What an assistant is told about itself with the context. CentralMemory is the user's answer about this assistant, or null
// while they have none. Rules are the user's own, from Settings. Question is there when the assistant should ask the user.
// Encryption says how the user's questions and answers are kept, and what to tell the user while they are not encrypted.
public sealed record TodayAssistantDto(
    bool? CentralMemory,
    string? Rules,
    string? Question,
    string? Encryption = null
);
