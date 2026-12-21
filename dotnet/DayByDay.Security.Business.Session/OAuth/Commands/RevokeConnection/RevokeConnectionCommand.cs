using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RevokeConnection;

internal sealed record RevokeConnectionCommand(Guid Id) : IRequest<bool>;
