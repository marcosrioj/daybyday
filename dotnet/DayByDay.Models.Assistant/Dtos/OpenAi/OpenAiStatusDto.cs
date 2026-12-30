namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// What OpenAI is used for: sorting email, and reading the text messages that people send to DayByDay.
public sealed record OpenAiStatusDto(OpenAiModelDto Email, OpenAiModelDto Sms);
