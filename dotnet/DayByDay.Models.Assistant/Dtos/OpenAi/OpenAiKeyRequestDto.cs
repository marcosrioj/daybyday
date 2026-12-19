namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// An OpenAI Platform API key. It is checked with OpenAI before it is saved and never returned.
public sealed record OpenAiKeyRequestDto(string Key);
