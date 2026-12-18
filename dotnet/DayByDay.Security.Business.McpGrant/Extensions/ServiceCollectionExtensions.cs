using DayByDay.Security.Business.McpGrant.Abstractions;
using DayByDay.Security.Business.McpGrant.Queries.GetMcpGrant;
using DayByDay.Security.Business.McpGrant.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Security.Business.McpGrant.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMcpGrantBusiness(this IServiceCollection services)
    {
        services.AddScoped<IMcpGrantService, McpGrantService>();
        services.AddMediatR(options =>
            options.RegisterServicesFromAssemblyContaining<McpGrantsGetMcpGrantQueryHandler>()
        );
        return services;
    }
}
