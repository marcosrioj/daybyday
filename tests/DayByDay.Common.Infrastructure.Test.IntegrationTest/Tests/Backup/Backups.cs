using DayByDay.Operations.Business.Backup.Archive;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

internal static class Backups
{
    // A user who keeps nothing yet.
    public static BackupSnapshot Empty(DateTimeOffset createdUtc) =>
        new(createdUtc, [], [], [], [], [], new([], [], [], [], [], [], [], []), null);
}
