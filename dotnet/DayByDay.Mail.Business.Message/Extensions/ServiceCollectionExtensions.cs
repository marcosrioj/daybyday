using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using DayByDay.Mail.Business.Message.Service;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Mail.Business.Message.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMessageBusiness(
        this IServiceCollection services,
        string? directory = null
    )
    {
        var root = directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR");
        services.TryAddSingleton<ICurrentUser, OwnerUser>();
        // Each request reads and writes the mail state of the user it acts for.
        services.AddScoped(provider => new MailStore(
            MailFolders.For(root, provider.GetRequiredService<ICurrentUser>().UserId)
        ));
        services.AddScoped(provider => new MailInstallation(
            UserRoles.IsOwner(provider.GetRequiredService<ICurrentUser>().UserId)
                ? provider.GetRequiredService<MailStore>()
                : new MailStore(root)
        ));
        services.AddSingleton(new MailMailboxes(root));
        services.AddSingleton<IUserDataEraser>(new MailEraser(root));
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
        services.AddScoped<MailPushSync>();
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
