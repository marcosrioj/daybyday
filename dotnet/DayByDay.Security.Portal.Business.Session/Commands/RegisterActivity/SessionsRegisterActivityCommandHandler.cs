using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.RegisterActivity;

public sealed class SessionsRegisterActivityCommandHandler(Vault vault)
    : IRequestHandler<SessionsRegisterActivityCommand, bool>
{
    public Task<bool> Handle(SessionsRegisterActivityCommand command, CancellationToken ct)
    {
        vault.Authorize(command.SessionToken, activity: true);
        return Task.FromResult(true);
    }
}
