using MediatR;

namespace DayByDay.Security.Business.Session.Commands.DisconnectGoogle;

public sealed record DisconnectGoogleCommand() : IRequest<bool>;
