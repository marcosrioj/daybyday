using MediatR;

namespace DayByDay.Operations;

public sealed class BackupService(ISender sender)
{
    public Task<Guid> Request(CancellationToken ct) => sender.Send(new QueueBackupCommand(), ct);
    public Task<BackupReport> Report(CancellationToken ct) => sender.Send(new BackupQuery(), ct);
}
