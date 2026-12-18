using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Automation.Common.Domain.BusinessRules.Run;

public static class RunRules
{
    public static void RequirePending(string status)
    {
        if (status is not ("queued" or "waiting_for_unlock"))
        {
            throw ApiErrorException.Conflict;
        }
    }

    public static void RequireApproval(string status)
    {
        if (status != "waiting_for_approval")
        {
            throw ApiErrorException.Conflict;
        }
    }

    public static void ValidateApproval(
        string kind,
        bool simulate,
        int version,
        int? currentVersion,
        DateTimeOffset? expiresUtc,
        DateTimeOffset now
    )
    {
        if (
            kind != "review"
            || simulate
            || version != currentVersion
            || expiresUtc == null
            || expiresUtc <= now
        )
        {
            throw ApiErrorException.Conflict;
        }
    }
}
