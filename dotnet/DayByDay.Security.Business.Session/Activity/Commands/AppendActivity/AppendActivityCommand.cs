using DayByDay.Models.Security.Dtos.Activity;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.AppendActivity;

internal sealed record AppendActivityCommand(ActivityAppendRequestDto Request, Guid? McpEntryId)
    : IRequest<Guid>;
