using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

// Older archives and safety copies made with unreadable settings contain records only. Archives before version 4 carry
// no planning data or question history, and restoring one leaves the current tasks, events and history alone.
public sealed record BackupSnapshot(
    DateTimeOffset CreatedUtc,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags,
    BackupSettings? Settings = null,
    QuestionVersionEntry[]? QuestionVersions = null,
    PlanningBackup? Planning = null
);

// Tasks, events and everything that belongs to them. Each array holds whole rows.
public sealed record PlanningBackup(
    TaskListEntry[] TaskLists,
    CalendarEntry[] Calendars,
    TaskEntry[] Tasks,
    TaskItemEntry[] TaskItems,
    EventEntry[] Events,
    AttachmentEntry[] Attachments,
    RecordVersionEntry[] Versions
);

// The version 3 data layout, kept to verify the checksum of version 3 archives exactly as they were written.
internal sealed record SnapshotV3(
    DateTimeOffset CreatedUtc,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags,
    BackupSettings? Settings = null
);

// The version 2 data layout, kept to verify the checksum of older archives exactly as they were written.
internal sealed record SnapshotV2(
    DateTimeOffset CreatedUtc,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags
);
