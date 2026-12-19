using DayByDay.Models.Assistant.Dtos.ChatGpt;

namespace DayByDay.Assistant.Business.ChatGpt.Abstractions;

public interface IChatGptService
{
    Task<ChatGptStatusDto> Status(CancellationToken ct);
    Task<ChatGptModelDto[]> Models(CancellationToken ct);
    Task<string> Begin(CancellationToken ct);
    Task<bool> Configure(ChatGptSettingsRequestDto request, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);

    // Sends one plan-billed request with the selected model and returns the JSON object for the schema.
    Task<string> Respond(ChatGptPrompt prompt, CancellationToken ct);
}
