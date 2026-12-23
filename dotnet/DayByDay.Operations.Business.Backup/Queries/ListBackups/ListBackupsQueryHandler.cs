using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Persistence;
using MediatR;

namespace DayByDay.Operations.Business.Backup.Queries.ListBackups;

internal sealed class ListBackupsQueryHandler(BackupFiles files)
    : IRequestHandler<ListBackupsQuery, BackupPageDto>
{
    public async Task<BackupPageDto> Handle(ListBackupsQuery request, CancellationToken ct)
    {
        if (request.Offset < 0 || request.Limit is < 1 or > BackupFiles.MaxStored)
        {
            throw new ApiErrorException("invalid_input");
        }
        var rows = await files.All(ct);
        BackupDto[] page =
        [
            .. rows.OrderByDescending(row => row.SavedUtc)
                .ThenByDescending(row => row.Id)
                .Skip(request.Offset)
                .Take(request.Limit),
        ];
        return new BackupPageDto(page, request.Offset + page.Length < rows.Length, rows.Length, files.Limit);
    }
}
