using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.SetVariable;

internal sealed record SetVariableCommand(string Name, string Value) : IRequest<bool>;
