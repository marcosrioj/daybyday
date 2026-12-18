using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Commands.QueueBackup;
using DayByDay.Operations.Business.Backup.Queries.GetBackupReport;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Operations.Dtos.Backup;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Service;

public sealed class BackupService(ISender sender) : IBackupService
{
    public async Task<Guid> Request(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Queue");
        return await sender.Send(new BackupsQueueBackupCommand(), ct);
    }

    public async Task<BackupReportDto> Report(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Report");
        return await sender.Send(new BackupsGetBackupReportQuery(), ct);
    }
}
