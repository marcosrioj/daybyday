using MediatR;
using Npgsql;

namespace DayByDay.Operations;

public sealed class BackupQueryHandler(NpgsqlDataSource db) : IRequestHandler<BackupQuery, BackupReport>
{
    public async Task<BackupReport> Handle(BackupQuery request, CancellationToken ct)
    {
        await using var q = db.CreateCommand("select id,requested_utc,status,completed_utc,size_bytes from operations.backups order by requested_utc desc,id limit 50");
        await using var r = await q.ExecuteReaderAsync(ct);
        List<BackupEntry> items = [];
        while (await r.ReadAsync(ct))
            items.Add(new(r.GetGuid(0), r.GetDateTime(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetInt64(4), r.GetString(2) == "failed" ? "backup_failed" : null));
        return new(Environment.GetEnvironmentVariable("BACKUP_ROOT") ?? "/backups",
            int.Parse(Environment.GetEnvironmentVariable("BACKUP_HOURS") ?? "6"), items);
    }
}
