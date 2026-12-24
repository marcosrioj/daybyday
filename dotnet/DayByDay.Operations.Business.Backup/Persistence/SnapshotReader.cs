using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Archive;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal sealed class SnapshotReader
{
    private int remaining = BackupArchive.MaxBytes;

    // Stop reading a large database as soon as the data alone exceeds the archive limit.
    // The encoder also checks the size of the completed envelope. A row that is stored encrypted is opened first, because
    // the archive holds its text.
    public async Task<T[]> Read<T>(IQueryable<T> rows, CancellationToken ct, Action<T>? open = null)
        where T : class
    {
        var result = new List<T>();
        await foreach (var row in rows.AsNoTracking().AsAsyncEnumerable().WithCancellation(ct))
        {
            open?.Invoke(row);
            Count(row);
            result.Add(row);
        }
        return result.ToArray();
    }

    public void Count<T>(T row)
    {
        remaining -= JsonSerializer.SerializeToUtf8Bytes(row, ArchiveJson.File).Length;
        if (remaining < 0)
        {
            throw new ApiErrorException("backup_too_large", 413);
        }
    }
}
