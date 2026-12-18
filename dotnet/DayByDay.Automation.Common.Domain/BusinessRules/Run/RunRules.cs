using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Automation.Common.Domain.BusinessRules.Run;

public static class RunRules
{
    public static void RequirePending(string status)
    {
        if (status != "queued")
        {
            throw ApiErrorException.Conflict;
        }
    }
}
