using DayByDay.Models.Security.Dtos.McpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;

internal sealed record GetMcpAccessQuery : IRequest<McpAccessDto>;
