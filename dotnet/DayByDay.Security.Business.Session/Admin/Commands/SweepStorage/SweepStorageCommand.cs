using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.SweepStorage;

internal sealed record SweepStorageCommand(string Area) : IRequest<bool>;
