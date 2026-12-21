using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.ConfigureOpenAi;

// Save the model for one connection and select that connection for every OpenAI request. The plan
// catalogue lists each model's efforts. The Platform list does not, so one small request checks the pair.
internal sealed class ConfigureOpenAiCommandHandler(
    OpenAiConnections connections,
    ChatGptAccount chatgpt,
    PlatformAccount platform,
    OpenAiResponses responses
) : IRequestHandler<ConfigureOpenAiCommand, bool>
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    private static readonly OpenAiPrompt Probe = new(
        "Answer with the JSON object the schema describes and set ready to true.",
        "Check that this model can answer DayByDay.",
        "daybyday_model_check",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["ready"] = new JsonObject { ["type"] = "boolean" } },
            ["required"] = new JsonArray("ready"),
            ["additionalProperties"] = false,
        }
    );

    public async Task<bool> Handle(ConfigureOpenAiCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var provider = OpenAiConnections.Checked(request.Provider);
        if (provider == OpenAiProviders.ChatGpt)
        {
            connections.RequireOwner();
        }
        if (provider == OpenAiProviders.Platform)
        {
            await Platform(request, ct);
        }
        else
        {
            await Plan(request, ct);
        }
        connections.Select(provider);
        return true;
    }

    private async Task Plan(OpenAiSettingsRequestDto request, CancellationToken ct)
    {
        var profile = chatgpt.Profile();
        var connection = await connections.Open(OpenAiProviders.ChatGpt, ct);
        var model = Pick(await connections.Models(connection, ct), request, effortRequired: true);
        ct.ThrowIfCancellationRequested();
        // Reread after the provider call so a concurrent sign-in or renewal keeps its tokens.
        var current = chatgpt.Profile();
        if (current.Subject != profile.Subject)
        {
            throw ApiErrorException.Conflict;
        }
        chatgpt.Save(current with { Model = model.Id, Effort = request.Effort });
    }

    private async Task Platform(OpenAiSettingsRequestDto request, CancellationToken ct)
    {
        var profile = platform.Profile();
        var connection = new OpenAiConnection(OpenAiProviders.Platform, profile.Key!);
        var model = Pick(await connections.Models(connection, ct), request, effortRequired: false);
        try
        {
            await responses.Create(connection, model.Id, request.Effort, Probe, Deadline, ct);
        }
        catch (ApiErrorException error) when (error.Message == "openai_rejected")
        {
            throw new ApiErrorException("openai_model_invalid");
        }
        ct.ThrowIfCancellationRequested();
        var current = platform.Profile();
        if (current.Key != profile.Key)
        {
            throw ApiErrorException.Conflict;
        }
        platform.Save(current with { Model = model.Id, Effort = request.Effort });
    }

    // A plan model with listed efforts needs one of them. A Platform model may keep its default.
    private static OpenAiModelDto Pick(
        OpenAiModelDto[] models,
        OpenAiSettingsRequestDto request,
        bool effortRequired
    )
    {
        var model = models.FirstOrDefault(item => item.Id == request.Model);
        if (
            model == null
            || (
                request.Effort == null
                    ? effortRequired && model.Efforts.Length != 0
                    : !model.Efforts.Contains(request.Effort)
            )
        )
        {
            throw new ApiErrorException("openai_model_invalid");
        }
        return model;
    }
}
