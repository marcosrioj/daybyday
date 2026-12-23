namespace DayByDay.Planning.Business.TaskItem.Sync;

// What one step of a sync sent to a provider. Stopped means that the account has to be connected again, so the steps after
// it wait for the next run.
internal sealed record SyncStepResult(int Pushed, int Retrying, int Truncated, string[] Notes, bool Stopped);
