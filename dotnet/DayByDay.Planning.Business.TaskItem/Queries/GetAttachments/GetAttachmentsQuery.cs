using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachments;

internal sealed record GetAttachmentsQuery(string Kind, string OwnerId) : IRequest<AttachmentDto[]>;
