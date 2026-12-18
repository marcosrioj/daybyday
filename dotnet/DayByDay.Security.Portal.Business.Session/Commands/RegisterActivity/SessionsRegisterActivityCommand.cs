using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.RegisterActivity;

public sealed class SessionsRegisterActivityCommand : IRequest<bool>
{
    public required string? SessionToken
    {
        get; init;
    }
}
