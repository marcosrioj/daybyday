namespace DayByDay.Planning.Business.TaskItem.Sync;

// A manual import refuses as a whole when its result would pass a limit. The ongoing sync never refuses: it skips the
// new remote records that no longer fit and reports how many it left out.
internal enum ImportMode
{
    Manual,
    Sync,
}
