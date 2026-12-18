using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

public sealed record BackupSnapshot(
    DateTimeOffset CreatedUtc,
    RoutineRow[] Routines,
    RunRow[] Runs,
    ActivityEntry[] Activity,
    QuestionEntry[] Questions,
    Tag[] Tags,
    QuestionTag[] QuestionTags
);
