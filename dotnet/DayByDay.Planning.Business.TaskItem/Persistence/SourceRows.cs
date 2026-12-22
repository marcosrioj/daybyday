using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// One source makes one task and one event. The database refuses a second row with the same source or ID.
internal static class SourceRows
{
    // Two creates of one source can both find nothing and insert. The database keeps the first and refuses the other,
    // through the record or through the first step of its history, whichever is written first.
    public static bool Refused(DbUpdateException error) =>
        error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } refused
        && refused.ConstraintName
            is "tasks_external"
                or "events_external"
                or "tasks_pkey"
                or "events_pkey"
                or "record_versions_record";

    // What the activity log keeps of a creation: where the record came from and nothing of what it says.
    public static FieldChange[] Log(RecordSource? named) =>
        named is { } source ? [new("Source", null, $"{source.Provider}: {source.ExternalId}")] : [];
}
