using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.ConnectGoogle;

public sealed class ConnectGoogleCommandHandler(IGoogleConnection google)
    : IRequestHandler<ConnectGoogleCommand, string>
{
    public Task<string> Handle(ConnectGoogleCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return google.Complete(command.Browser, command.Origin, command.State, command.Code, ct);
    }
}
