using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteAttachment;

internal sealed class DeleteAttachmentCommandHandler(AttachmentStore store)
    : IRequestHandler<DeleteAttachmentCommand, bool>
{
    public Task<bool> Handle(DeleteAttachmentCommand request, CancellationToken ct) =>
        store.Delete(request.AttachmentId, ct);
}
