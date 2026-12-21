using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddAttachment;

internal sealed record AddAttachmentCommand(string Kind, string OwnerId, AttachmentCreateRequestDto File)
    : IRequest<string>;
