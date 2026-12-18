using DayByDay.Models.Operations.Dtos.Backup;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.GetBackupReport;

public sealed record BackupsGetBackupReportQuery : IRequest<BackupReportDto>;
