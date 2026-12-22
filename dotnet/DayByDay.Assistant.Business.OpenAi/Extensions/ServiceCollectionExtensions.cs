using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Assistant.Business.OpenAi.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOpenAiBusiness(this IServiceCollection services)
    {
        // The key and model come from the host's environment. A test or another host registers its own first.
        services.TryAddSingleton(_ => OpenAiOptions.FromEnvironment());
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
