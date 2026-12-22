namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// The current user's access to one provider's tasks and calendar. The host answers from the user's integrations.
public interface IPlanningCredentials
{
    // A stable ID of the connected account when the user allowed tasks and calendars, or null. Never calls the provider.
    string? Account(string provider);

    // A current access token, or null when the provider is not connected.
    ValueTask<string?> GetAccessToken(string provider, CancellationToken ct);
}
