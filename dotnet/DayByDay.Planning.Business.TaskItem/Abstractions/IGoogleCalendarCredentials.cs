namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleCalendarCredentials
{
    ValueTask<string?> GetAccessToken(CancellationToken ct);
}
