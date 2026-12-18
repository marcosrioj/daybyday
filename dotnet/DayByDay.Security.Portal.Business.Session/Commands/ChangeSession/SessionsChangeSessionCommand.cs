using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.ChangeSession;

public sealed class SessionsChangeSessionCommand : IRequest<bool>
{
    public required SessionChangeRequestDto Request
    {
        get; init;
    }
}
