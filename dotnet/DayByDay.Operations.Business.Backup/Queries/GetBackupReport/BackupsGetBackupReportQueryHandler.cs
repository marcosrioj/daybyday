using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Options;
using DayByDay.Operations.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DayByDay.Operations.Business.Backup.Queries.GetBackupReport;

public sealed class BackupsGetBackupReportQueryHandler(
    OperationsDbContext db,
    IOptions<BackupOptions> settings
) : IRequestHandler<BackupsGetBackupReportQuery, BackupReportDto>
{
    public async Task<BackupReportDto> Handle(BackupsGetBackupReportQuery request, CancellationToken ct)
    {
        var records = await db
            .Backups.AsNoTracking()
            .OrderByDescending(backup => backup.RequestedUtc)
            .ThenBy(backup => backup.Id)
            .Take(50)
            .Select(backup => new
            {
                backup.Id,
                backup.RequestedUtc,
                backup.Status,
                backup.CompletedUtc,
                backup.SizeBytes,
            })
            .ToArrayAsync(ct);
        var items = records
            .Select(backup => new BackupEntryDto(
                backup.Id,
                backup.RequestedUtc.UtcDateTime,
                backup.Status,
                backup.CompletedUtc?.UtcDateTime,
                backup.SizeBytes,
                backup.Status == "failed" ? "backup_failed" : null
            ))
            .ToArray();
        return new BackupReportDto(settings.Value.Path, settings.Value.Hours, items);
    }
}
