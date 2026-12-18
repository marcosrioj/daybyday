using DayByDay.Operations.Common.Persistence.DbContext;
using DayByDay.Operations.Common.Persistence.Entities;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.QueueBackup;

public sealed class BackupsQueueBackupCommandHandler(OperationsDbContext db)
    : IRequestHandler<BackupsQueueBackupCommand, Guid>
{
    public async Task<Guid> Handle(BackupsQueueBackupCommand request, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        db.Backups.Add(new BackupRequest { Id = id });
        await db.SaveChangesAsync(ct);
        return id;
    }
}
