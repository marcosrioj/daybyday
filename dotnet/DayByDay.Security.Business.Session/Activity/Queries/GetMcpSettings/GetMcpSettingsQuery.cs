using DayByDay.Models.Security.Dtos.McpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetMcpSettings;

internal sealed record GetMcpSettingsQuery : IRequest<McpSettingsDto>;
