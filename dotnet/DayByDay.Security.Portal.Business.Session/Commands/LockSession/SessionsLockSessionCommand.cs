using MediatR;

namespace DayByDay.Security.Portal.Business.Session.Commands.LockSession;

public sealed class SessionsLockSessionCommand : IRequest<bool>;
