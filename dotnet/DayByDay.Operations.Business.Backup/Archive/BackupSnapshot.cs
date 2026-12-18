using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

public sealed record BackupSnapshot(
    DateTimeOffset CreatedUtc,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags
);
