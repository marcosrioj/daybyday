using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Commands.UploadBackup;

internal sealed class UploadBackupCommandHandler(BackupGate gate, BackupFiles files, ICurrentUser user)
    : IRequestHandler<UploadBackupCommand, Guid>
{
    public async Task<Guid> Handle(UploadBackupCommand request, CancellationToken ct)
    {
        using var lease = gate.BeginBackup(user.UserId);
        var bytes = await BackupUpload.Read(request.Body, request.Size, ct);
        var snapshot = BackupArchive.Decode(bytes);
        return await files.Save(snapshot, bytes, "upload", ct);
    }
}
