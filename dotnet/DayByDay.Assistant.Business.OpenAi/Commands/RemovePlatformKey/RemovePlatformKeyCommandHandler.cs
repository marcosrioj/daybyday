using DayByDay.Assistant.Business.OpenAi.Platform;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.RemovePlatformKey;

// Removes the local copy only. Revoke the key in the OpenAI Platform dashboard as well.
internal sealed class RemovePlatformKeyCommandHandler(PlatformAccount platform)
    : IRequestHandler<RemovePlatformKeyCommand, bool>
{
    public Task<bool> Handle(RemovePlatformKeyCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(platform.Remove());
    }
}
