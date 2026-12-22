using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.ListBackups;

internal sealed class ListBackupsQueryHandler(BackupFiles files)
    : IRequestHandler<ListBackupsQuery, BackupPageDto>
{
    public Task<BackupPageDto> Handle(ListBackupsQuery request, CancellationToken ct)
    {
        return files.List(request.Offset, request.Limit, ct);
    }
}
