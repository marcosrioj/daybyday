using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.LockSession;

public sealed class SessionsLockSessionCommandHandler(Vault vault)
    : IRequestHandler<SessionsLockSessionCommand, bool>
{
    public Task<bool> Handle(SessionsLockSessionCommand command, CancellationToken ct)
    {
        vault.Lock();
        return Task.FromResult(true);
    }
}
