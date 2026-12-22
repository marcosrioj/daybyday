using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.CreateBackup;

internal sealed class CreateBackupCommandHandler(BackupGate gate, BackupDatabase database, ICurrentUser user)
    : IRequestHandler<CreateBackupCommand, Guid>
{
    public async Task<Guid> Handle(CreateBackupCommand request, CancellationToken ct)
    {
        using var lease = gate.BeginBackup(user.UserId);
        return await database.Create(ct);
    }
}
