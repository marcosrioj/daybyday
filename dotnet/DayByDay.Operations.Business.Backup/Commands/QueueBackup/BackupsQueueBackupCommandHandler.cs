using MediatR;
using Npgsql;

namespace DayByDay.Operations.Business.Backup.Commands.QueueBackup;

public sealed class BackupsQueueBackupCommandHandler(NpgsqlDataSource db) : IRequestHandler<BackupsQueueBackupCommand, Guid>
{
    public async Task<Guid> Handle(BackupsQueueBackupCommand request, CancellationToken ct)
    {
        await using var command = db.CreateCommand("insert into operations.backups(id) values(gen_random_uuid()) returning id");
        return (Guid)(await command.ExecuteScalarAsync(ct))!;
    }
}
