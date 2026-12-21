using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Gmail for the user a request acts for. The owner keeps the installation's grant. A member uses their own encrypted
// grant and its Gmail permissions, so nobody reads or sends from another person's mailbox.
public sealed class UserMailCredentials(
    ICurrentUser user,
    GoogleMailCredentials owner,
    IGoogleGrantVault vault,
    MemberCalendarCredentials member
) : IGoogleMailCredentials
{
    public string? Account() =>
        UserRoles.IsOwner(user.UserId) ? owner.Account()
        : Grant() is { AllowsMail: true } grant ? grant.Email
        : null;

    public bool CanModify() =>
        UserRoles.IsOwner(user.UserId) ? owner.CanModify() : Grant()?.AllowsMailModify == true;

    public async ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct)
    {
        if (UserRoles.IsOwner(user.UserId))
        {
            return await owner.GetAccess(ct);
        }
        if (Grant() is not { AllowsMail: true } grant)
        {
            return null;
        }
        return await member.GetAccessToken(user.UserId, ct) is { } token
            ? new GoogleMailAccess(grant.Email, token, grant.AllowsMailModify)
            : null;
    }

    private GoogleCalendarGrant? Grant()
    {
        try
        {
            return vault.Peek(user.UserId);
        }
        catch (ApiErrorException)
        {
            return null;
        }
    }
}
