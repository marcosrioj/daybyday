namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleOccurrenceCredentials
{
    ValueTask<string?> GetAccessToken(CancellationToken ct);
}
