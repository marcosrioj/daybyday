using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// Says what the test tells it to say, one answer for each request, and keeps what it was asked.
internal sealed class OpenAiFake : IOpenAiService
{
    public Queue<string> Outputs { get; } = new();

    // The same for an answer that depends on the question, such as the number of an entry in its list. These come first.
    public Queue<Func<OpenAiPrompt, string>> Answers { get; } = new();
    public List<OpenAiPrompt> Prompts { get; } = [];
    public Exception? Failure { get; set; }

    // Runs while a request is on its way, for what changes meanwhile.
    public Func<Task>? During { get; set; }

    public OpenAiStatusDto Current { get; set; } =
        new(new(true, null, "sample-model", "low"), new(true, null, "sample-model", "low"));

    public Task<OpenAiStatusDto> Status(CancellationToken ct) => Task.FromResult(Current);

    public async Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct)
    {
        Prompts.Add(prompt);
        if (During is { } during)
        {
            During = null;
            await during();
        }
        if (Failure != null)
        {
            throw Failure;
        }
        if (Answers.TryDequeue(out var answer))
        {
            return answer(prompt);
        }
        return Outputs.TryDequeue(out var output) ? output : throw new ApiErrorException("openai_quota", 429);
    }
}
