using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Assistant.Business.OpenAi.Abstractions;

public interface IOpenAiService
{
    // Whether the host has a key and a model. Nothing here contacts OpenAI.
    Task<OpenAiStatusDto> Status(CancellationToken ct);

    // Sends one request with the host's key and model and returns the JSON object for the schema.
    Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct);
}
