using DayByDay.Operations.Business.Backup.Abstractions;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.DownloadBackup;

internal sealed record DownloadBackupQuery(Guid Id) : IRequest<BackupDownload>;
