using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.AuthorizeChatGpt;

internal sealed class AuthorizeChatGptCommandHandler(ChatGptAccount account, OpenAiConnections connections)
    : IRequestHandler<AuthorizeChatGptCommand, string>
{
    public Task<string> Handle(AuthorizeChatGptCommand command, CancellationToken ct)
    {
        connections.RequireOwner();
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(account.Begin());
    }
}
