namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// The connection in use and the model and reasoning level saved for each connection, without credentials.
// A backup restores it. Provider is chatgpt or platform.
public sealed record OpenAiChoiceDto(
    string Provider,
    string? ChatGptModel,
    string? ChatGptEffort,
    string? PlatformModel,
    string? PlatformEffort
);
