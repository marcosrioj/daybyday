using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachment;

// MissingScope is the permission that a file of a question needs and the caller does not hold.
internal sealed record GetAttachmentQuery(string AttachmentId, string? MissingScope = null)
    : IRequest<AttachmentContentDto>;
