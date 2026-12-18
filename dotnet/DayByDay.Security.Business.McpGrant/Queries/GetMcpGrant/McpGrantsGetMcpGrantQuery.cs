using DayByDay.Models.Security.Dtos.McpGrant;
using MediatR;

namespace DayByDay.Security.Business.McpGrant.Queries.GetMcpGrant;

public sealed class McpGrantsGetMcpGrantQuery : IRequest<McpGrantDto>;
