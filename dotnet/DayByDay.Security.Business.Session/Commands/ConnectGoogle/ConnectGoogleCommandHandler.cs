using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.ConnectGoogle;

public sealed class ConnectGoogleCommandHandler(IGoogleConnection google)
    : IRequestHandler<ConnectGoogleCommand, bool>
{
    public Task<bool> Handle(ConnectGoogleCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return google.Complete(command.Browser, command.State, command.Code, ct);
    }
}
