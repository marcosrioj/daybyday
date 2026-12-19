using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.AuthorizeChatGpt;

internal sealed class AuthorizeChatGptCommandHandler(ChatGptAccount account)
    : IRequestHandler<AuthorizeChatGptCommand, string>
{
    public Task<string> Handle(AuthorizeChatGptCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(account.Begin());
    }
}
