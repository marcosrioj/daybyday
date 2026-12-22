namespace DayByDay.Common.Infrastructure.Telemetry;

// How an undo is described on each record it restored.
public static class UndoneChange
{
    public static FieldChange Of(int changes, int records) =>
        new(
            "Undone",
            null,
            $"{changes} change{(changes == 1 ? "" : "s")}" + (records == 1 ? "" : $" in {records} records")
        );
}
