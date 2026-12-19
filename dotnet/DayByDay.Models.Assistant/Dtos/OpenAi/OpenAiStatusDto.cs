namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// Provider is the connection every OpenAI request uses. Problem names a stable reason when it is not ready.
public sealed record OpenAiStatusDto(
    string Provider,
    bool Ready,
    string? Problem,
    ChatGptStatusDto ChatGpt,
    PlatformStatusDto Platform
);
