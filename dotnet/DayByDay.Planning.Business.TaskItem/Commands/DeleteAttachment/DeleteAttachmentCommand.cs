using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteAttachment;

// MissingScope is the permission that a file of a question needs and the caller does not hold.
internal sealed record DeleteAttachmentCommand(string AttachmentId, string? MissingScope = null)
    : IRequest<bool>;
