using MediatR;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace DayByDay.Operations;

public sealed record BackupQuery : IRequest<BackupReport>;
public sealed record BackupReport(string Path, int Hours, List<BackupEntry> Items);
public sealed record BackupEntry(Guid Id, DateTime RequestedUtc, string Status, DateTime? CompletedUtc, long? SizeBytes, string? Error);
public sealed record QueueBackupCommand : IRequest<Guid>;

public sealed class QueueBackupCommandHandler(NpgsqlDataSource db) : IRequestHandler<QueueBackupCommand, Guid>
{
    public async Task<Guid> Handle(QueueBackupCommand request, CancellationToken ct)
    {
        await using var q = db.CreateCommand("insert into operations.backups(id) values(gen_random_uuid()) returning id");
        return (Guid)(await q.ExecuteScalarAsync(ct))!;
    }
}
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
public sealed class BackupService(ISender sender)
{
    public Task<Guid> Request(CancellationToken ct) => sender.Send(new QueueBackupCommand(), ct);
    public Task<BackupReport> Report(CancellationToken ct) => sender.Send(new BackupQuery(), ct);
}
[ApiController, Route("api/operations/backups")]
public sealed class BackupController(BackupService service) : ControllerBase
{
    [HttpGet] public Task<BackupReport> Get(CancellationToken ct) => service.Report(ct);
    [HttpPost, ProducesResponseType<Guid>(202)] public async Task<ActionResult<Guid>> Queue(CancellationToken ct) => Accepted(await service.Request(ct));
}
