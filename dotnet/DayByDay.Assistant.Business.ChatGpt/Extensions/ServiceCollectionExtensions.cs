using DayByDay.Assistant.Business.ChatGpt.Abstractions;
using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Assistant.Business.ChatGpt.Service;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Assistant.Business.ChatGpt.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddChatGptBusiness(this IServiceCollection services)
    {
        var address = Environment.GetEnvironmentVariable("DAY_CHATGPT_CALLBACK_ADDRESS");
        services.AddSingleton(
            new ChatGptStore(Environment.GetEnvironmentVariable("DAY_CHATGPT_DIR") ?? "/run/chatgpt")
        );
        // Docker forwards the published loopback port to the container's private interface.
        services.AddSingleton(
            new ChatGptCallback(address is "0.0.0.0" ? address : "127.0.0.1", ChatGptCallback.DefaultPort)
        );
        services.AddSingleton(provider => new ChatGptAccount(
            provider.GetRequiredService<ChatGptStore>(),
            provider.GetRequiredService<TimeProvider>(),
            Provider(TimeSpan.FromSeconds(20), 256 * 1024),
            provider.GetRequiredService<ChatGptCallback>()
        ));
        services.AddSingleton(_ => new ChatGptCatalog(Provider(TimeSpan.FromSeconds(20), 2 * 1024 * 1024)));
        // The handler bounds each request separately. Keep the transport limit above it.
        services.AddSingleton(_ => new ChatGptResponses(Provider(TimeSpan.FromSeconds(60), 4 * 1024 * 1024)));
        services.AddScoped<IChatGptService, ChatGptService>();
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<ChatGptService>());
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
