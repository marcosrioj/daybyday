namespace DayByDay.Planning.Business.TaskItem.Persistence;

// What an edit of a task or an event confirms: the record and the etag it has now.
internal sealed record RecordEditResult(string Id, string Etag);
