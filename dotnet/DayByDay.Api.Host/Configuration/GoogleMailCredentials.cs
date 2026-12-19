using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Gmail uses the same refresh grant as Tasks and Calendar, only when consent included both Gmail scopes.
public sealed class GoogleMailCredentials(GoogleGrantStore grants, IGoogleCalendarCredentials calendar)
    : IGoogleMailCredentials
{
    public string? Account()
    {
        try
        {
            return grants.Settings() is { } client && grants.Read(client) is { AllowsMail: true } grant
                ? grant.Email
                : null;
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or JsonException or ApiErrorException)
        {
            return null;
        }
    }

    public async ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct)
    {
        if (Account() is not { } email)
        {
            return null;
        }
        return await calendar.GetAccessToken(ct) is { } token ? new GoogleMailAccess(email, token) : null;
    }
}
