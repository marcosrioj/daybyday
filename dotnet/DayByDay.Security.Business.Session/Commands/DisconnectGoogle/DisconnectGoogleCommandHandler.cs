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
        // Everyone disconnects their own grant. The owner's disconnect also ends consent that is still open.
        if (UserRoles.IsOwner(user.UserId))
        {
            google.CancelPending();
        }
        await vault.Remove(user.UserId, ct);
        return true;
    }
}
