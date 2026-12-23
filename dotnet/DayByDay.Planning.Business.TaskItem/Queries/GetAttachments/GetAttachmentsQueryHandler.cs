using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachments;

internal sealed class GetAttachmentsQueryHandler(TaskStore store, AttachmentStore attachments)
    : IRequestHandler<GetAttachmentsQuery, AttachmentDto[]>
{
    public async Task<AttachmentDto[]> Handle(GetAttachmentsQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var owner = await attachments.Owner(db, query.Kind, query.OwnerId, ct);
        var rows = await db
            .Attachments.AsNoTracking()
            .Where(row => row.UserId == store.UserId && row.OwnerKind == query.Kind && row.OwnerId == owner)
            .OrderBy(row => row.CreatedUtc)
            .ThenBy(row => row.Id)
            .ToArrayAsync(ct);
        return rows.Select(AttachmentStore.ToDto).ToArray();
    }
}
