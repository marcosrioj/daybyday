using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.DisconnectChatGpt;

// Returns false when local access was removed but OpenAI did not confirm revocation.
internal sealed class DisconnectChatGptCommandHandler(ChatGptAccount account, OpenAiConnections connections)
    : IRequestHandler<DisconnectChatGptCommand, bool>
{
    public Task<bool> Handle(DisconnectChatGptCommand command, CancellationToken ct)
    {
        connections.RequireOwner();
        return account.Disconnect(ct);
    }
}
