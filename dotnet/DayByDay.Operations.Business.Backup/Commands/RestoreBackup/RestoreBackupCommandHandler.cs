using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.RestoreBackup;

internal sealed class RestoreBackupCommandHandler(BackupGate gate, BackupFiles files, BackupDatabase database)
    : IRequestHandler<RestoreBackupCommand, Guid>
{
    public async Task<Guid> Handle(RestoreBackupCommand request, CancellationToken ct)
    {
        if (request.Confirmation != "RESTORE")
        {
            throw new ApiErrorException("restore_confirmation");
        }
        using var lease = gate.BeginBackup(restore: true);
        var snapshot = await files.Load(request.Id, ct);
        return await database.Restore(snapshot, ct);
    }
}
