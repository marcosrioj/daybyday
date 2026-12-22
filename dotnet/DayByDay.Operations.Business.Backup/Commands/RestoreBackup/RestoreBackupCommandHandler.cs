using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.RestoreBackup;

// The restore pauses the user it acts for and nobody else. It waits for that user's open requests and sync run to end,
// refuses that user's new ones until it finishes, and leaves every other user working.
internal sealed class RestoreBackupCommandHandler(
    BackupGate gate,
    BackupFiles files,
    BackupDatabase database,
    ICurrentUser user
) : IRequestHandler<RestoreBackupCommand, Guid>
{
    public async Task<Guid> Handle(RestoreBackupCommand request, CancellationToken ct)
    {
        if (request.Confirmation != "RESTORE")
        {
            throw new ApiErrorException("restore_confirmation");
        }
        using var lease = await gate.BeginRestore(user.UserId, ct);
        var snapshot = await files.Load(request.Id, ct);
        return await database.Restore(snapshot, request.Id, ct);
    }
}
