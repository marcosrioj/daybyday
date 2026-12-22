using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Gmail for the user a request acts for. It shares the user's Tasks and Calendar grant: reading and sending are
// required and managing mail is optional (the gmail.modify scope). Nobody reads or sends from another person's mailbox.
public sealed class UserMailCredentials(ICurrentUser user, IGoogleGrantVault vault, GoogleAccessTokens tokens)
    : IGoogleMailCredentials
{
    public string? Account() => Grant() is { AllowsMail: true } grant ? grant.Email : null;

    public bool CanModify() => Grant()?.AllowsMailModify == true;

    public async ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct)
    {
        if (Grant() is not { AllowsMail: true } grant)
        {
            return null;
        }
        return await tokens.GetAccessToken(user.UserId, ct) is { } token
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
