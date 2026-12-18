using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.SetupSession;

public sealed class SessionsSetupSessionCommand : IRequest<string>
{
    public required SessionSetupRequestDto Request
    {
        get; init;
    }
    public required string InitialMcpKeyHash
    {
        get; init;
    }
}
