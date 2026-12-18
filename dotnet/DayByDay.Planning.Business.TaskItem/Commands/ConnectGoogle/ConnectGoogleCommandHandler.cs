using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ConnectGoogle;

internal sealed class ConnectGoogleCommandHandler(IGoogleConnection connection)
    : IRequestHandler<ConnectGoogleCommand, bool>
{
    public Task<bool> Handle(ConnectGoogleCommand command, CancellationToken ct) =>
        connection.Connect(command.Request, ct);
}
