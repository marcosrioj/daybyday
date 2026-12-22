namespace DayByDay.Assistant.Business.OpenAi.Configuration;

// The one OpenAI Platform key and model every user of the installation shares. The host supplies them as environment
// variables, so nothing is written to disk and nothing is stored in the database. The key is never logged or returned.
//
//   DAY_OPENAI_API_KEY    the Platform API key (required)
//   DAY_OPENAI_MODEL      the model that answers every request (required)
//   DAY_OPENAI_REASONING  an optional reasoning level: none, minimal, low, medium, high, xhigh or max
public sealed record OpenAiOptions(string? Key, string? Model, string? Effort)
{
    public static OpenAiOptions FromEnvironment() =>
        new(Read("DAY_OPENAI_API_KEY"), Read("DAY_OPENAI_MODEL"), Read("DAY_OPENAI_REASONING"));

    // The first step that keeps a request from being sent, or null when the host is ready.
    public string? Problem =>
        Key == null ? "openai_key_required"
        : Model == null ? "openai_model_required"
        : Effort != null && !Efforts.Contains(Effort) ? "openai_reasoning_invalid"
        : null;

    // Execution modes such as ultra and persistent are not fixed efforts for one request.
    internal static readonly string[] Efforts = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];

    public override string ToString() => "OpenAiOptions";

    private static string? Read(string name) =>
        Environment.GetEnvironmentVariable(name) is { } value && value.Trim() is { Length: > 0 } text
            ? text
            : null;
}
