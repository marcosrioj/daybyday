using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Configuration;

// The one OpenAI Platform key, model and reasoning level every user of the installation shares.
//
//   ENV_OPENAI_API_KEY    the Platform API key (required). Only the host's environment supplies it. It is never stored
//                         in the database, logged or returned.
//   ENV_OPENAI_MODEL      the model that answers every request (required)
//   ENV_OPENAI_REASONING  an optional reasoning level. Without one the model decides.
//
// The last two are variables: the value an admin saved, else the environment's.
public sealed record OpenAiOptions(string? Key, string? Model, string? Effort)
{
    public static OpenAiOptions From(IVariables variables) =>
        new(
            Text(Environment.GetEnvironmentVariable("ENV_OPENAI_API_KEY")),
            Text(variables.Get(Variables.OpenAiModel)),
            Text(variables.Get(Variables.OpenAiReasoning))
        );

    // The first step that keeps a request from being sent, or null when the host is ready.
    public string? Problem =>
        Key == null ? "openai_key_required"
        : Model == null ? "openai_model_required"
        : null;

    public override string ToString() => "OpenAiOptions";

    private static string? Text(string? value) => value?.Trim() is { Length: > 0 } text ? text : null;
}
