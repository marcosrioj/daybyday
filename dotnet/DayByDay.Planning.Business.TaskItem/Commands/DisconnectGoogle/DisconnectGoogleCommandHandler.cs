using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DisconnectGoogle;

internal sealed class DisconnectGoogleCommandHandler(IGoogleConnection connection)
    : IRequestHandler<DisconnectGoogleCommand, bool>
{
    public Task<bool> Handle(DisconnectGoogleCommand command, CancellationToken ct) =>
        connection.Disconnect(ct);
}
