using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteAttachment;

internal sealed record DeleteAttachmentCommand(string AttachmentId) : IRequest<bool>;
