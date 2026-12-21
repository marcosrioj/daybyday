using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.DisconnectGoogle;

public sealed class DisconnectGoogleCommandHandler(
    IGoogleConnection google,
    IGoogleGrantVault vault,
    ICurrentUser user
) : IRequestHandler<DisconnectGoogleCommand, bool>
{
    public async Task<bool> Handle(DisconnectGoogleCommand command, CancellationToken ct)
    {
        // A member disconnects their own grant. Only the owner can take down the installation's Google connection.
        if (!UserRoles.IsOwner(user.UserId))
        {
            await vault.Remove(user.UserId, ct);
            return true;
        }
        return google.Disconnect();
    }
}
