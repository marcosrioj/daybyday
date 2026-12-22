using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.ResetVariable;

internal sealed record ResetVariableCommand(string Name) : IRequest<bool>;
