using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachments;

internal sealed class GetAttachmentsQueryHandler(AttachmentStore store)
    : IRequestHandler<GetAttachmentsQuery, AttachmentDto[]>
{
    public Task<AttachmentDto[]> Handle(GetAttachmentsQuery request, CancellationToken ct) =>
        store.List(request.Kind, request.OwnerId, ct);
}
