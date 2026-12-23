using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.DownloadBackup;

internal sealed class DownloadBackupQueryHandler(BackupFiles files)
    : IRequestHandler<DownloadBackupQuery, BackupDownload>
{
    public async Task<BackupDownload> Handle(DownloadBackupQuery request, CancellationToken ct)
    {
        var (summary, content) = await files.Read(request.Id, ct);
        var name =
            $"daybyday-{summary.CreatedUtc:yyyyMMdd-HHmmss}-{request.Id.ToString("N")[..8]}.daybyday.json";
        return new BackupDownload(new MemoryStream(content, writable: false), name);
    }
}
