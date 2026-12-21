using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachment;

internal sealed class GetAttachmentQueryHandler(AttachmentStore store)
    : IRequestHandler<GetAttachmentQuery, AttachmentContentDto>
{
    public Task<AttachmentContentDto> Handle(GetAttachmentQuery request, CancellationToken ct) =>
        store.Read(request.AttachmentId, ct);
}
