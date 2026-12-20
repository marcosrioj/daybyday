using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Assistant.Business.OpenAi.Abstractions;

public interface IOpenAiService
{
    Task<OpenAiStatusDto> Status(CancellationToken ct);
    Task<OpenAiModelDto[]> Models(string provider, CancellationToken ct);
    Task<bool> Configure(OpenAiSettingsRequestDto request, CancellationToken ct);
    Task<string> BeginChatGpt(CancellationToken ct);
    Task<bool> DisconnectChatGpt(CancellationToken ct);
    Task<bool> SavePlatformKey(OpenAiKeyRequestDto request, CancellationToken ct);
    Task<bool> RemovePlatformKey(CancellationToken ct);

    // Capture and restore only the saved choices. Neither operation contacts a provider.
    Task<OpenAiChoiceDto> CaptureChoice(CancellationToken ct);
    Task<bool> RestoreChoice(OpenAiChoiceDto choice, CancellationToken ct);

    // Sends one request through the selected connection and returns the JSON object for the schema.
    Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct);
}
