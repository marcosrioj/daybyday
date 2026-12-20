using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using DayByDay.Mail.Business.Message.Service;
using DayByDay.Mail.Business.Message.Sync;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Mail.Business.Message.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMessageBusiness(this IServiceCollection services)
    {
        services.AddSingleton(new MailStore(Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR")));
        services.AddSingleton(new MailEndpoint(Environment.GetEnvironmentVariable("DAY_MCP_HOSTNAME")));
        services.AddSingleton<MailGate>();
        services.AddSingleton(provider => new PushToken(
            new HttpClient(
                new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    UseProxy = false,
                    ActivityHeadersPropagator = null,
                }
            )
            {
                Timeout = TimeSpan.FromSeconds(12),
                MaxResponseContentBufferSize = 64 * 1024,
            },
            provider.GetRequiredService<TimeProvider>()
        ));
        services.AddScoped<MailTriage>();
        services.AddScoped<MailHistory>();
        services.AddScoped<IMailService, MailService>();
        services
            .AddHttpClient<GoogleMail>(client =>
            {
                // Each call sets its own deadline. This bound only stops a call that ignores it.
                client.Timeout = TimeSpan.FromSeconds(120);
                // Room for a 10 MiB attachment as base64url JSON or a long conversation.
                client.MaxResponseContentBufferSize = 16 * 1024 * 1024;
            })
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    UseProxy = false,
                    ActivityHeadersPropagator = null,
                }
            );
        return services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<MailService>());
    }
}
