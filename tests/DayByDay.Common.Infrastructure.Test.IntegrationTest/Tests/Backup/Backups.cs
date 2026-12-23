using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Queries.DownloadBackup;
using DayByDay.Operations.Business.Backup.Queries.ListBackups;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

internal static class Backups
{
    // A user who keeps nothing yet.
    public static BackupSnapshot Empty(DateTimeOffset createdUtc) =>
        new(createdUtc, [], [], [], [], [], new([], [], [], [], [], [], [], []), null);

    // The list and the download of these archives, as the page asks for them.
    public static Task<BackupPageDto> List(this BackupFiles files, int offset, int limit) =>
        new ListBackupsQueryHandler(files).Handle(new(offset, limit), default);

    public static Task<BackupDownload> Download(this BackupFiles files, Guid id) =>
        new DownloadBackupQueryHandler(files).Handle(new(id), default);
}
