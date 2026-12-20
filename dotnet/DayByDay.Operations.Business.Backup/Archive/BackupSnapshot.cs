using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

// Older archives and version 3 safety copies made with unreadable settings contain records only.
public sealed record BackupSnapshot(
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
