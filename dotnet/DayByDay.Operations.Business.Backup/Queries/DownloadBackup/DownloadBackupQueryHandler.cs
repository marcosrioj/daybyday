using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.DownloadBackup;

internal sealed class DownloadBackupQueryHandler(BackupFiles files)
    : IRequestHandler<DownloadBackupQuery, BackupDownload>
{
    public Task<BackupDownload> Handle(DownloadBackupQuery request, CancellationToken ct)
    {
        return files.Download(request.Id, ct);
    }
}
