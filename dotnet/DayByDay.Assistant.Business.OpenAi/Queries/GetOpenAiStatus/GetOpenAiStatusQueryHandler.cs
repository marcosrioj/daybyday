using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiStatus;

// Problem names the first step that keeps the selected connection from answering.
internal sealed class GetOpenAiStatusQueryHandler(
    OpenAiConnections connections,
    ChatGptAccount chatgpt,
    PlatformAccount platform
) : IRequestHandler<GetOpenAiStatusQuery, OpenAiStatusDto>
{
    public Task<OpenAiStatusDto> Handle(GetOpenAiStatusQuery query, CancellationToken ct)
    {
        // A member never sees the owner's ChatGPT sign-in, and cannot start one.
        var plan = connections.Owner
            ? chatgpt.Status()
            : new ChatGptStatusDto(false, false, null, null, null, "idle", null, null);
        var key = platform.Status();
        string provider;
        try
        {
            provider = connections.Provider();
        }
        catch (ApiErrorException)
        {
            return Task.FromResult(
                new OpenAiStatusDto(
                    connections.Owner ? OpenAiProviders.ChatGpt : OpenAiProviders.Platform,
                    false,
                    "openai_storage_unavailable",
                    plan,
                    key
                )
            );
        }
        var problem =
            provider == OpenAiProviders.Platform
                ? !key.Connected
                    ? "openai_key_required"
                    : key.Model == null
                        ? "openai_model_required"
                        : null
                : plan.SignInError == "storage"
                    ? "openai_storage_unavailable"
                    : !plan.Connected
                        ? "chatgpt_disconnected"
                        : !plan.PlanEnabled
                            ? "chatgpt_plan_disabled"
                            : plan.Model == null
                                ? "openai_model_required"
                                : null;
        return Task.FromResult(new OpenAiStatusDto(provider, problem == null, problem, plan, key));
    }
}
