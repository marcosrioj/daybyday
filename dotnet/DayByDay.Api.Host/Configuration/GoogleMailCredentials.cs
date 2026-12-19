using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Gmail uses the same refresh grant as Tasks and Calendar, only when consent included both Gmail scopes.
// Managing mail also needs the optional gmail.modify scope.
public sealed class GoogleMailCredentials(GoogleGrantStore grants, IGoogleCalendarCredentials calendar)
    : IGoogleMailCredentials
{
    public string? Account() => Grant()?.Email;

    public bool CanModify() => Grant()?.AllowsMailModify == true;

    public async ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct)
    {
        if (Grant() is not { } grant)
        {
            return null;
        }
        return await calendar.GetAccessToken(ct) is { } token
            ? new GoogleMailAccess(grant.Email, token, grant.AllowsMailModify)
            : null;
    }

    private GoogleCalendarGrant? Grant()
    {
        try
        {
            return grants.Settings() is { } client && grants.Read(client) is { AllowsMail: true } grant
                ? grant
                : null;
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or JsonException or ApiErrorException)
        {
            return null;
        }
    }
}
