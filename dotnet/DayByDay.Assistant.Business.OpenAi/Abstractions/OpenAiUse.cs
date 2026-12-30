namespace DayByDay.Assistant.Business.OpenAi.Abstractions;

// What a request is for. Each use has a model and a reasoning level that an admin can choose.
public enum OpenAiUse
{
    Email,
    Sms,
}
