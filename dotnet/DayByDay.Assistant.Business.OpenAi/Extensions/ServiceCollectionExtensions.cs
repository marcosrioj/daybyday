using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Service;
using DayByDay.Assistant.Business.OpenAi.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Assistant.Business.OpenAi.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOpenAiBusiness(this IServiceCollection services)
    {
        var address = Environment.GetEnvironmentVariable("DAY_CHATGPT_CALLBACK_ADDRESS");
        services.AddSingleton(
            new PrivateFile(Environment.GetEnvironmentVariable("DAY_OPENAI_DIR") ?? "/run/openai")
        );
        // Docker forwards the published loopback port to the container's private interface.
        services.AddSingleton(
            new ChatGptCallback(address is "0.0.0.0" ? address : "127.0.0.1", ChatGptCallback.DefaultPort)
        );
        services.AddSingleton(provider => new ChatGptAccount(
            provider.GetRequiredService<PrivateFile>(),
            provider.GetRequiredService<TimeProvider>(),
            Provider(TimeSpan.FromSeconds(20), 256 * 1024),
            provider.GetRequiredService<ChatGptCallback>()
        ));
        services.AddSingleton(_ => new ChatGptCatalog(Provider(TimeSpan.FromSeconds(20), 2 * 1024 * 1024)));
        services.AddSingleton<PlatformAccount>();
        services.AddSingleton(_ => new PlatformCatalog(Provider(TimeSpan.FromSeconds(20), 2 * 1024 * 1024)));
        // The handlers bound each request separately. Keep the transport limit above them.
        services.AddSingleton(_ => new OpenAiResponses(Provider(TimeSpan.FromSeconds(60), 4 * 1024 * 1024)));
        services.AddSingleton<OpenAiConnections>();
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
