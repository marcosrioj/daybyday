using DayByDay.Models.Operations.Dtos.Backup;

namespace DayByDay.Operations.Business.Backup.Abstractions;

public interface IBackupService
{
    Task<Guid> Request(CancellationToken ct);
    Task<BackupReportDto> Report(CancellationToken ct);
}
