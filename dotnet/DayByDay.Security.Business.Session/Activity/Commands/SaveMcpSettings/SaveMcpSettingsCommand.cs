using DayByDay.Models.Security.Dtos.McpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.SaveMcpSettings;

internal sealed record SaveMcpSettingsCommand(McpSettingsDto Settings) : IRequest<bool>;
