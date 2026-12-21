using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachment;

internal sealed record GetAttachmentQuery(string AttachmentId) : IRequest<AttachmentContentDto>;
