using DayByDay.Models.Security.Dtos.McpGrant;
using MediatR;

namespace DayByDay.Security.Business.McpGrant.Commands.ConfigureMcpGrant;

public sealed class McpGrantsConfigureMcpGrantCommand : IRequest<string>
{
    public required McpGrantConfigureRequestDto Request
    {
        get; init;
    }
}
