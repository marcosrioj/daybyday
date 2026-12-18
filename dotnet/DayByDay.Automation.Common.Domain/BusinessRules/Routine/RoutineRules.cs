using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Automation.Common.Domain.BusinessRules.Routine;

public static class RoutineRules
{
    public const int MaximumCount = 64;

    public static RoutineDefinition Prepare(
        Guid id,
        int version,
        string kind,
        string name,
        string cron,
        string zone,
        bool paused,
        DateTimeOffset now
    )
    {
        if (
            id == Guid.Empty
            || version < 0
            || version == int.MaxValue
            || kind is not ("plan" or "review" or "weekly")
            || string.IsNullOrWhiteSpace(name)
            || name.Length > 80
        )
        {
            throw new ApiErrorException("invalid_routine");
        }

        var nextUtc = Timeline.Preview(cron, zone, now)[0];
        return new(id, version + 1, kind, name, cron, zone, paused, nextUtc);
    }
}
