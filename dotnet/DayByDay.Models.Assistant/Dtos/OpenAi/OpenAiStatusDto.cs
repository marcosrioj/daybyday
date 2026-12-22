namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// Ready says whether the host has the OpenAI Platform key and model it needs. Problem names a stable reason when it
// does not. Model and Effort are the host's choice. The key never leaves the host.
public sealed record OpenAiStatusDto(bool Ready, string? Problem, string? Model, string? Effort);
