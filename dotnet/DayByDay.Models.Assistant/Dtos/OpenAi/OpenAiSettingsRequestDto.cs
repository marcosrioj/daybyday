namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// Provider is chatgpt or platform. Saving selects that connection and its model for every OpenAI request.
public sealed record OpenAiSettingsRequestDto(string Provider, string Model, string? Effort);
