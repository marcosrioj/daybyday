namespace DayByDay.Assistant.Business.OpenAi.Inference;

// One way to reach OpenAI. Provider decides how failures are named. Never log the token.
internal sealed record OpenAiConnection(string Provider, string Token)
{
    public override string ToString() => Provider;
}
