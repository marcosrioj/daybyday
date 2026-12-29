using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Configuration;

// The one OpenAI Platform key every user of the installation shares, and the model and reasoning level of each use.
//
//   ENV_OPENAI_API_KEY        the Platform API key (required). Only the host's environment supplies it. It is never
//                             stored in the database, logged or returned.
//   ENV_OPENAI_MODEL          the model that sorts email (required)
//   ENV_OPENAI_REASONING      an optional reasoning level. Without one the model decides.
//   ENV_OPENAI_SMS_MODEL      the model that reads text messages. Without one it is the model of email.
//   ENV_OPENAI_SMS_REASONING  its reasoning level. Without one it is the level of email.
//
// All but the key are variables: the value an admin saved, else the environment's.
public sealed record OpenAiOptions(
    string? Key,
    string? Model,
    string? Effort,
    string? SmsModel = null,
    string? SmsEffort = null
)
{
    public static OpenAiOptions From(IVariables variables) =>
        new(
            Text(Environment.GetEnvironmentVariable("ENV_OPENAI_API_KEY")),
            Text(variables.Get(Variables.OpenAiModel)),
            Text(variables.Get(Variables.OpenAiReasoning)),
            Text(variables.Get(Variables.OpenAiSmsModel)),
            Text(variables.Get(Variables.OpenAiSmsReasoning))
        );

    public string? ModelFor(OpenAiUse use) => use == OpenAiUse.Sms ? SmsModel ?? Model : Model;

    // Null when the model decides.
    public string? EffortFor(OpenAiUse use) =>
        use != OpenAiUse.Sms || SmsEffort == null ? Effort
        : SmsEffort == Variables.ModelDecides ? null
        : SmsEffort;

    // The first step that keeps a request from being sent, or null when the host is ready.
    public string? ProblemFor(OpenAiUse use) =>
        Key == null ? "openai_key_required"
        : ModelFor(use) == null ? "openai_model_required"
        : null;

    public override string ToString() => "OpenAiOptions";

    private static string? Text(string? value) => value?.Trim() is { Length: > 0 } text ? text : null;
}
