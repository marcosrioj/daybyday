namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface ITaskListService
{
    // Each write returns the confirmed ID of the list, or true for a deletion.
    Task<string> Create(string title, CancellationToken ct);
    Task<string> Rename(string id, string title, CancellationToken ct);

    // A list that holds tasks is deleted only with a destination for them or with deleteTasks.
    Task<bool> Delete(string id, string? moveToListId, bool deleteTasks, CancellationToken ct);
}
