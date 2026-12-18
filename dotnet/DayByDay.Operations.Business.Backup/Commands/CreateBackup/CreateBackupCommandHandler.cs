using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.CreateBackup;

internal sealed class CreateBackupCommandHandler(BackupGate gate, BackupDatabase database)
    : IRequestHandler<CreateBackupCommand, Guid>
{
    public async Task<Guid> Handle(CreateBackupCommand request, CancellationToken ct)
    {
        using var lease = gate.BeginBackup();
        return await database.Create(ct);
    }
}
