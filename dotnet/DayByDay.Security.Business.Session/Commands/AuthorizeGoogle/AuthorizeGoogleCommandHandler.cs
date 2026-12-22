using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.AuthorizeGoogle;

public sealed class AuthorizeGoogleCommandHandler(IGoogleConnection google, ICurrentUser user)
    : IRequestHandler<AuthorizeGoogleCommand, string>
{
    public Task<string> Handle(AuthorizeGoogleCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(
            google.Begin(
                command.Request,
                command.Browser,
                command.Origin,
                command.Purpose,
                command.ReturnTo,
                user.UserId
            )
        );
    }
}
