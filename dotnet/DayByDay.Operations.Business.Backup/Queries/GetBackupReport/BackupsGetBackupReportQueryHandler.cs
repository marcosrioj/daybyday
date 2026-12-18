using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Options;
using MediatR;
using Microsoft.Extensions.Options;
using Npgsql;

namespace DayByDay.Operations.Business.Backup.Queries.GetBackupReport;

public sealed class BackupsGetBackupReportQueryHandler(NpgsqlDataSource db, IOptions<BackupOptions> settings)
    : IRequestHandler<BackupsGetBackupReportQuery, BackupReportDto>
{
    public async Task<BackupReportDto> Handle(BackupsGetBackupReportQuery request, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            select id,requested_utc,status,completed_utc,size_bytes
            from operations.backups order by requested_utc desc,id limit 50
            """);
        await using var reader = await command.ExecuteReaderAsync(ct);
        List<BackupEntryDto> items = [];
        while (await reader.ReadAsync(ct))
        {
            var status = reader.GetString(2);
            items.Add(new BackupEntryDto(reader.GetGuid(0), reader.GetDateTime(1), status,
                reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                reader.IsDBNull(4) ? null : reader.GetInt64(4),
                status == "failed" ? "backup_failed" : null));
        }
        return new BackupReportDto(settings.Value.Path, settings.Value.Hours, items);
    }
}
