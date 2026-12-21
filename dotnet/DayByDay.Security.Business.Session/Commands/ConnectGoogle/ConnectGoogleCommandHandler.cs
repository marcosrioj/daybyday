using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.ConnectGoogle;

public sealed class ConnectGoogleCommandHandler(IGoogleConnection google, SignedInUser signedIn)
    : IRequestHandler<ConnectGoogleCommand, string>
{
    public async Task<string> Handle(ConnectGoogleCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = await google.CompleteSignIn(
            command.Browser,
            command.Origin,
            command.State,
            command.Code,
            ct
        );
        signedIn.UserId = result.UserId;
        return result.Destination;
    }
}
