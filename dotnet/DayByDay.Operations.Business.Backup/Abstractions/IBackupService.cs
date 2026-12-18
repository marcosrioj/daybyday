using DayByDay.Models.Operations.Dtos.Backup;

namespace DayByDay.Operations.Business.Backup.Abstractions;

public interface IBackupService
{
    Task<BackupPageDto> List(int offset, int limit, CancellationToken ct);
    Task<BackupDownload> Download(Guid id, CancellationToken ct);
    Task<Guid> Create(CancellationToken ct);
    Task<Guid> Upload(Stream body, long? size, CancellationToken ct);
    Task<Guid> Restore(Guid id, string confirmation, CancellationToken ct);
}
