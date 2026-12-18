using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.IssueMcpKey;

internal sealed class IssueMcpKeyCommandHandler(McpKeyStore keys)
    : IRequestHandler<IssueMcpKeyCommand, string>
{
    public Task<string> Handle(IssueMcpKeyCommand command, CancellationToken ct) =>
        Task.FromResult(keys.Issue(command.Request, ct));
}
