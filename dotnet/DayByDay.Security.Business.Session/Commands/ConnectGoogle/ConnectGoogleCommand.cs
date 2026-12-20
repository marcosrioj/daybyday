using MediatR;

namespace DayByDay.Security.Business.Session.Commands.ConnectGoogle;

public sealed record ConnectGoogleCommand(string Browser, string Origin, string State, string Code)
    : IRequest<string>;
