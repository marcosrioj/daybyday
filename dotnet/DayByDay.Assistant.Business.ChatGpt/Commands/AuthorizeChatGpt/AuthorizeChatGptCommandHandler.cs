using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.AuthorizeChatGpt;

internal sealed class AuthorizeChatGptCommandHandler(ChatGptAccount account)
    : IRequestHandler<AuthorizeChatGptCommand, string>
{
    public Task<string> Handle(AuthorizeChatGptCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(account.Begin());
    }
}
