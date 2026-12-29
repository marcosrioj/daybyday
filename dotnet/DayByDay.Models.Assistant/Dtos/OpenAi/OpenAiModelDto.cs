namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// Ready says whether the host has the OpenAI Platform key and the model that this use needs. Problem names a stable reason
// when it does not. Model and Effort are the ones in use. Effort is null when the model decides. The key never leaves the
// host.
public sealed record OpenAiModelDto(bool Ready, string? Problem, string? Model, string? Effort);
