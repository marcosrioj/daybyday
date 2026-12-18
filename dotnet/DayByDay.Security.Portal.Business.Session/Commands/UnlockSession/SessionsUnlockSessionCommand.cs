using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.UnlockSession;

public sealed class SessionsUnlockSessionCommand : IRequest<string>
{
    public required SessionUnlockRequestDto Request
    {
        get; init;
    }
}
