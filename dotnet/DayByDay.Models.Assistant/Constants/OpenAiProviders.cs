namespace DayByDay.Models.Assistant.Constants;

// The two ways DayByDay can reach OpenAI. Both use the same Responses API request.
public static class OpenAiProviders
{
    public const string ChatGpt = "chatgpt";
    public const string Platform = "platform";

    public static bool IsValid(string? value) => value is ChatGpt or Platform;
}
