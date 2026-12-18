using MediatR;
using Npgsql;

namespace DayByDay.Operations;

public sealed class QueueBackupCommandHandler(NpgsqlDataSource db) : IRequestHandler<QueueBackupCommand, Guid>
{
    public async Task<Guid> Handle(QueueBackupCommand request, CancellationToken ct)
    {
        await using var q = db.CreateCommand("insert into operations.backups(id) values(gen_random_uuid()) returning id");
        return (Guid)(await q.ExecuteScalarAsync(ct))!;
    }
}
