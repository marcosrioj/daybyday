using DayByDay.Models.Security.Dtos.McpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.IssueMcpKey;

internal sealed record IssueMcpKeyCommand(McpAccessRequestDto Request) : IRequest<string>;
