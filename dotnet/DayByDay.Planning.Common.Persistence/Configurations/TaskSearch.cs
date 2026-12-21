namespace DayByDay.Planning.Common.Persistence.Configurations;

// The shadow properties that hold a task title and description without accents. Read them with
// EF.Property<string>(row, TaskSearch.Title) in a query. No code writes them.
public static class TaskSearch
{
    public const string Title = "TitleFolded";
    public const string Description = "DescriptionFolded";
}
