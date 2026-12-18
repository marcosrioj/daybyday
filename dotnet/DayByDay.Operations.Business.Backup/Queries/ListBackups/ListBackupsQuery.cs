using DayByDay.Models.Operations.Dtos.Backup;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.ListBackups;

internal sealed record ListBackupsQuery(int Offset, int Limit) : IRequest<BackupPageDto>;
