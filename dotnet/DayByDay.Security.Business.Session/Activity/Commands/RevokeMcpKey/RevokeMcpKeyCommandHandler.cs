using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RevokeMcpKey;

internal sealed class RevokeMcpKeyCommandHandler(McpKeyStore keys)
    : IRequestHandler<RevokeMcpKeyCommand, bool>
{
    public Task<bool> Handle(RevokeMcpKeyCommand command, CancellationToken ct) =>
        Task.FromResult(keys.Revoke(command.ExpectedKeyId, ct));
}
