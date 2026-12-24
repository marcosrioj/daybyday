using System.Data;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Operations.Business.Backup.Commands.CreateBackup;

internal sealed class CreateBackupCommandHandler(
    BackupGate gate,
    BackupFiles files,
    BackupCapture capture,
    BackupConfiguration configuration,
    KnowledgeDbContext knowledge,
    IUserKeys keys,
    ICurrentUser user
) : IRequestHandler<CreateBackupCommand, Guid>
{
    public async Task<Guid> Handle(CreateBackupCommand request, CancellationToken ct)
    {
        using var lease = gate.BeginBackup(user.UserId);
        var settings = await configuration.Capture(ct);
        // The gate keeps this key from changing until the backup ends.
        var key = await keys.Get(user.UserId, ct);
        await using var tx = await knowledge.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            ct
        );
        var snapshot = await capture.Read(tx, key, settings, strict: true, ct);
        await tx.CommitAsync(ct);
        return await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", ct);
    }
}
