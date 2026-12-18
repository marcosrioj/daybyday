using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.DisconnectGoogle;

public sealed class DisconnectGoogleCommandHandler(IGoogleConnection google)
    : IRequestHandler<DisconnectGoogleCommand, bool>
{
    public Task<bool> Handle(DisconnectGoogleCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(google.Disconnect());
    }
}
