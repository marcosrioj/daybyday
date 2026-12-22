using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.MoveStorage;

internal sealed record MoveStorageCommand(string Area) : IRequest<bool>;
