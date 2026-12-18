using System.Runtime.CompilerServices;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries;

public sealed class TaskPageReader(PlanningDbContext dbContext, Vault vault)
{
    public const int PageSize = 200;

    private async IAsyncEnumerable<TaskItemDto> ReadDocuments(
        [EnumeratorCancellation] CancellationToken ct = default
    )
    {
        DateTimeOffset? lastDate = null;
        var lastId = Guid.Empty;
        while (true)
        {
            // Continue after the last physical row, even if the whole batch was hidden.
            var page = dbContext
                .Items.AsNoTracking()
                .Where(item =>
                    lastDate == null
                    || item.CreatedUtc < lastDate
                    || (item.CreatedUtc == lastDate && item.Id > lastId)
                )
                .OrderByDescending(item => item.CreatedUtc)
                .ThenBy(item => item.Id)
                .Take(PageSize)
                .Select(item => new
                {
                    item.Id,
                    item.CreatedUtc,
                    item.Version,
                    item.Payload,
                });

            var count = 0;
            await foreach (var row in page.AsAsyncEnumerable().WithCancellation(ct))
            {
                count++;
                lastDate = row.CreatedUtc;
                lastId = row.Id;
                yield return vault.Decrypt<TaskItemDto>($"item/{row.Id}/{row.Version}", row.Payload);
            }

            if (count < PageSize)
            {
                yield break;
            }
        }
    }

    // Kind is encrypted. Apply the public offset only after excluding legacy documents.
    internal IAsyncEnumerable<TaskItemDto> Read(int offset, int limit) =>
        ReadDocuments().Where(item => item.Kind == "task").Skip(offset).Take(limit);
}
