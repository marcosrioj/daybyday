using MediatR;

namespace DayByDay.Security.Business.Session.Commands.LockSession;

public sealed class SessionsLockSessionCommand : IRequest<bool>;
