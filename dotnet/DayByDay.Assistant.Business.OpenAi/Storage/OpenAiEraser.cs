using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// Removes a member's saved key and model choice when the owner removes them. Nothing is revoked at OpenAI, so a
// member who wants the key gone there deletes it in their own OpenAI account.
internal sealed class OpenAiEraser(OpenAiFiles files) : IUserDataEraser
{
    public string Module => "openai";

    public Task Erase(Guid userId, CancellationToken ct)
    {
        files.Remove(userId);
        return Task.CompletedTask;
    }
}
