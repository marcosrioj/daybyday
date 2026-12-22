using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Commands.CreateBackup;
using DayByDay.Operations.Business.Backup.Commands.RestoreBackup;
using DayByDay.Operations.Business.Backup.Commands.UploadBackup;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Queries.DownloadBackup;
using DayByDay.Operations.Business.Backup.Queries.ListBackups;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Service;

internal sealed class BackupService(ISender sender) : IBackupService
{
    public async Task<BackupPageDto> List(int offset, int limit, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.List");
        return await sender.Send(new ListBackupsQuery(offset, limit), ct);
    }

    public async Task<BackupDownload> Download(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Download");
        return await sender.Send(new DownloadBackupQuery(id), ct);
    }

    public async Task<Guid> Create(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Create");
        return await sender.Send(new CreateBackupCommand(), ct);
    }

    public async Task<Guid> Upload(Stream body, long? size, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Upload");
        return await sender.Send(new UploadBackupCommand(body, size), ct);
    }

    public async Task<Guid> Restore(Guid id, string confirmation, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Backup.Restore");
        return await sender.Send(new RestoreBackupCommand(id, confirmation), ct);
    }
}
