using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.SetupSession;

public sealed class SessionsSetupSessionCommand : IRequest<string>
{
    public required SessionSetupRequestDto Request
    {
        get; init;
    }
}
