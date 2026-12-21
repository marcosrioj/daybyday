using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddAttachment;

internal sealed class AddAttachmentCommandHandler(AttachmentStore store)
    : IRequestHandler<AddAttachmentCommand, string>
{
    public Task<string> Handle(AddAttachmentCommand request, CancellationToken ct) =>
        store.Add(request.Kind, request.OwnerId, request.File, ct);
}
