using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

// Everything one user keeps in DayByDay. No row names its user, so an archive can be restored on another installation,
// where the same person has another user ID. Settings are null in a safety copy made while they could not be read.
public sealed record BackupSnapshot(
    DateTimeOffset CreatedUtc,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags,
    QuestionVersionEntry[] QuestionVersions,
    PlanningBackup Planning,
    BackupSettings? Settings
);

// Tasks, events and everything that belongs to them. Each array holds whole rows.
public sealed record PlanningBackup(
    LinkedAccountBackup[] Accounts,
    TaskListEntry[] TaskLists,
    CalendarEntry[] Calendars,
    TaskEntry[] Tasks,
    TaskItemEntry[] TaskItems,
    EventEntry[] Events,
    AttachmentBackup[] Attachments,
    RecordVersionEntry[] Versions
);

// The account at a provider that the linked records belong to. When another account is connected after a restore, the
// next sync matches the records again instead of trusting these links.
public sealed record LinkedAccountBackup(string Provider, string Account);

// A file with its bytes, which live in the object store and not in the row.
public sealed record AttachmentBackup(
    Guid Id,
    string OwnerKind,
    Guid OwnerId,
    string FileName,
    string ContentType,
    string Sha256,
    byte[] Content,
    DateTimeOffset CreatedUtc
);
