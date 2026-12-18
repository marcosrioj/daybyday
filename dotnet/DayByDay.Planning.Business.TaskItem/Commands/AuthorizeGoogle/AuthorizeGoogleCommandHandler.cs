using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AuthorizeGoogle;

internal sealed class AuthorizeGoogleCommandHandler(IGoogleConnection connection)
    : IRequestHandler<AuthorizeGoogleCommand, string>
{
    public Task<string> Handle(AuthorizeGoogleCommand command, CancellationToken ct) =>
        connection.Authorize(command.Request, ct);
}
