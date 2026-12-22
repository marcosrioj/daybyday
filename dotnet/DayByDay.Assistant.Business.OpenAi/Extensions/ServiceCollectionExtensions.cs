using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Service;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Assistant.Business.OpenAi.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOpenAiBusiness(this IServiceCollection services)
    {
        // Built for each request, so a model or level that an admin saves applies to the next one. A test or another host
        // registers its own first.
        services.TryAddSingleton<IVariables>(EnvironmentVariables.Default);
        services.TryAddTransient(provider => OpenAiOptions.From(provider.GetRequiredService<IVariables>()));
        // The handler bounds each request separately. Keep the transport limit above it.
        services.AddSingleton(_ => new OpenAiResponses(Provider(TimeSpan.FromSeconds(60), 4 * 1024 * 1024)));
        services.AddScoped<IOpenAiService, OpenAiService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<OpenAiService>());
    }

    private static HttpClient Provider(TimeSpan timeout, long buffer) =>
        new(
            new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ActivityHeadersPropagator = null,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            }
        )
        {
            Timeout = timeout,
            MaxResponseContentBufferSize = buffer,
        };
}
