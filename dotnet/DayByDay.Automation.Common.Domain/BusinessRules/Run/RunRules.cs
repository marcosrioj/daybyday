using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Automation.Common.Domain.BusinessRules.Run;

public static class RunRules
{
    public static DateOnly? ActionDate(DateOnly? scheduled, DateOnly? deadline) =>
        scheduled == null || deadline < scheduled ? deadline : scheduled;

    public static void RequirePending(string status)
    {
        if (status != "queued")
        {
            throw ApiErrorException.Conflict;
        }
    }
}
